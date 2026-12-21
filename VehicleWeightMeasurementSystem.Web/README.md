# Vehicle Weight Measurement System — Real-Time Monitoring Web App

ASP.NET Core MVC dashboard for the existing `VehicleWeightDB` database. It is a
**read-only** monitoring application: it never inserts, updates or deletes
vehicles, axles, lines or crime codes.

## What it shows

- Live vehicle rows joined from `dbo.Vehicles`, `dbo.Lines` and `dbo.Axles`
  (`Vehicles.LineId -> Lines.Id`, `Axles.VehicleId -> Vehicles.Id`).
- Plate, class, line/station, speed, gross weight, permitted weight, overweight,
  axle count, raw crime codes and violation status.
- Rows are highlighted from the **existing** `Vehicles.CrimeCodes` value:
  - red: speed code (`2056` by default),
  - orange: weight code (`2020` by default),
  - purple: both codes,
  - normal: no code.
- Search by plate, violation filter, sortable columns and newest-first order.
- Database health, last update time, SignalR connection state and Hikvision
  camera state.

## Architecture

```
SQL Server (Vehicles / Axles / Lines)
        │  index seeks once per second
        ▼
VehiclePollingService (single BackgroundService)
        │  snapshot + changed rows only
        ▼
VehicleMonitorCache ──► SignalR hub ──► browser DataGrid (no page reload)
        │
        └──► /api/vehicles/latest (initial load / fallback polling)

Hikvision RTSP ──► FFmpeg ──► HLS playlist/segments ──► HLS.js in the browser
                  (supervised, auto-reconnect)
```

### Change detection without an updated-at column

`Vehicles` has no `rowversion` or update timestamp. The poller therefore uses
two cheap, index-backed reads per cycle:

1. `Id > lastMaxId`, ordered by the clustered primary key (new rows).
2. The newest `RecentWindowSize` existing IDs, re-read to detect updates
   (including axle rows inserted after the vehicle row).

Rows are fingerprinted in memory. Only rows whose fingerprint changed are sent
through SignalR, which prevents duplicate notifications. The loop is sequential,
so polling cycles can never overlap.

## Configuration

The web app uses exactly two JSON files. The environment selects which one
is loaded automatically at startup; no other environment-specific JSON file
is read.

| `ASPNETCORE_ENVIRONMENT` | Configuration file |
| --- | --- |
| `Development` | `appsettings.json` |
| `Production` (also the default when unset) | `appsettings.Production.json` |

The launch profile in `Properties/launchSettings.json` sets `Development` for
local runs. Any other environment name fails fast with a clear startup error.
Configuration sources are applied in this order, with later sources winning:

1. The selected environment JSON file.
2. User Secrets (Development only).
3. Environment variables.
4. Command-line arguments.

Both files contain the same configuration keys and non-secret defaults. They
use the same integrated-security connection string convention as the WinForms
application, so no database password is stored in source control:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=.;Database=VehicleWeightDB;Trusted_Connection=True;TrustServerCertificate=True;"
}
```

When SQL Server authentication or a different server is needed, supply the
complete connection string through the environment instead of editing a
committed JSON file. Environment variable names use `__` for section
separators.

### Secrets (never committed)

The committed configuration has an empty `Camera:Password`. Supply the camera
secret and any credential-bearing connection string through a secure provider.

Development:

```powershell
# User Secrets (recommended for local development)
dotnet user-secrets set "Camera:Password" "your-camera-password" --project VehicleWeightMeasurementSystem.Web

# Or override the connection string for SQL authentication
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=.;Database=VehicleWeightDB;User ID=your-user;Password=your-password;TrustServerCertificate=True;" --project VehicleWeightMeasurementSystem.Web
```

Production (environment variables, IIS application settings, or another host
secret provider):

```powershell
$env:ConnectionStrings__DefaultConnection = "Server=.;Database=VehicleWeightDB;User ID=your-user;Password=your-password;TrustServerCertificate=True;"
$env:Camera__Password = "your-camera-password"
```

Environment variables also work during local development and override both
the JSON file and User Secrets. User Secrets is only loaded in Development;
Production must provide its secrets through the host environment or another
secure provider.

The camera password is only used to build the RTSP URI on the server. It is
not rendered in HTML, is not part of any HTTP response, and is not written to
logs. RTSP credentials are URL-encoded (including `@`) with
`Uri.EscapeDataString`.

### Authentication

The application uses ASP.NET Core cookie authentication. Every MVC page, API,
SignalR hub and camera endpoint requires an authenticated user by default. Only
`/Account/Login`, `/Account/AccessDenied`, `/Home/Error` and static assets are
anonymous.

Authentication is configured through the strongly typed `Authentication`
section (read from `IConfiguration`):

| Key | Default | Meaning |
| --- | --- | --- |
| `Authentication:Username` | `Police` in both JSON files | Login username |
| `Authentication:PasswordHash` | Identity hash in both JSON files (never plaintext) | ASP.NET Core Identity password hash |
| `Authentication:CookieExpirationMinutes` | `480` | Authentication ticket lifetime |
| `Authentication:RememberMeDays` | `30` | Persistent cookie lifetime when **Remember Me** is checked |
| `Authentication:SlidingExpiration` | `true` | Renew the ticket while the user is active |
| `Authentication:LoginAttemptsPerMinute` | `5` | Per-IP login POST attempts allowed in a one-minute fixed window |

Passwords are verified with `PasswordHasher<object>` against the configured
hash. Usernames are trimmed, normalized with Unicode Form KC and compared
case-insensitively. Credentials are never logged, echoed into the page, placed
in URLs or stored in browser storage.

Both `appsettings.json` and `appsettings.Production.json` include the local
deployment username and an Identity password hash (never plaintext). Generate
a new hash with `Microsoft.AspNetCore.Identity.PasswordHasher<object>` and
override the credentials through User Secrets in Development or environment
variables/another secret provider in Production:

```powershell
dotnet user-secrets set "Authentication:Username" "your-username" --project VehicleWeightMeasurementSystem.Web
dotnet user-secrets set "Authentication:PasswordHash" "GENERATED_PASSWORD_HASH" --project VehicleWeightMeasurementSystem.Web
```

```powershell
$env:Authentication__Username = "your-production-username"
$env:Authentication__PasswordHash = "GENERATED_PASSWORD_HASH"
```

Security behavior:

- Cookies are `HttpOnly` and `SameSite=Lax`; `Secure` is always set in
  Production and follows the request scheme in Development.
- Logout is a POST action protected by an antiforgery token and clears the
  authentication cookie. All unsafe MVC requests validate antiforgery tokens
  by default.
- Unauthenticated MVC page requests redirect to `/Account/Login`. Requests to
  `/api`, `/hubs`, `/camera` and AJAX requests receive `401` (or `403`) JSON
  responses instead of HTML redirects.
- Login POST is rate limited per client IP. Excess attempts receive HTTP `429`
  with a Persian notice and `Retry-After: 60`.
- Production enables HSTS and redirects HTTP requests to HTTPS.

### Query timeouts and report export

| Key | Default | Meaning |
| --- | --- | --- |
| `Monitoring:CommandTimeoutSeconds` | `60` | Timeout for live dashboard polling queries |
| `Reporting:CommandTimeoutSeconds` | `180` | Timeout for report search, export and line lookups |
| `Reporting:MaxExportRows` | `250000` | Maximum number of rows allowed in one Excel export |

Reports are read-only. Paged report results are filtered, sorted and paginated
by SQL Server. Excel exports fetch at most `MaxExportRows + 1` filtered rows
without a SQL `ORDER BY` and apply the same ordering in memory, so SQL Server
does not need a large sort memory grant while generating the workbook. Exports
with more than `MaxExportRows` matching rows are rejected with a validation
message.

### FFmpeg

Browsers cannot play RTSP directly, so the server uses FFmpeg to produce HLS.
FFmpeg must be installed on the web server, or `Camera:FfmpegPath` must point to
`ffmpeg.exe`. The service checks `PATH` and common Windows install locations. If
FFmpeg is missing, the dashboard still works and the camera panel shows a clear
status message instead of crashing.

Useful camera settings:

| Key | Default | Meaning |
| --- | --- | --- |
| `Camera:PreferredStream` | `sub` | `sub` or `main` Hikvision channel |
| `Camera:MainStreamPath` | `/Streaming/Channels/101` | mainstream RTSP path |
| `Camera:SubStreamPath` | `/Streaming/Channels/102` | substream RTSP path |
| `Camera:Transcode` | `true` | H.264 transcoding for browser compatibility |
| `Camera:HlsSegmentSeconds` | `1` | HLS segment length |
| `Camera:StaleStreamSeconds` | `12` | reconnect if the playlist stops updating |
| `Camera:ReconnectDelaySeconds` | `5` | initial reconnect delay |
| `Camera:MaxReconnectDelaySeconds` | `30` | capped exponential backoff |

The HLS output is written to `App_Data/hls` under the content root and served
through `/camera/hls/{name}` with path-traversal protection. The `App_Data`
runtime directory is git-ignored.

## Run

Development (launch profile sets `ASPNETCORE_ENVIRONMENT=Development`):

```powershell
dotnet run --project VehicleWeightMeasurementSystem.Web
```

The development profile listens on `http://localhost:5080`.

Production (set secrets in the environment first as shown above, including
`Authentication__Username` and `Authentication__PasswordHash`):

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
dotnet run --project VehicleWeightMeasurementSystem.Web --no-launch-profile
```

To publish and run the published output:

```powershell
dotnet publish VehicleWeightMeasurementSystem.Web -c Release -o publish
$env:ASPNETCORE_ENVIRONMENT = "Production"
dotnet .\publish\VehicleWeightMeasurementSystem.Web.dll
```

Both `appsettings.json` and `appsettings.Production.json` are included in the
publish output, and the same environment-based selection applies.

## HTTP endpoints

All endpoints below require authentication except the account pages marked
anonymous. Data endpoints return `401`/`403` instead of redirecting to Login.

| Endpoint | Purpose |
| --- | --- |
| `GET /Account/Login` | login page (anonymous) |
| `POST /Account/Login` | sign in (anonymous, antiforgery + rate limited) |
| `POST /Account/Logout` | sign out and clear the cookie (antiforgery protected) |
| `GET /Account/AccessDenied` | access-denied page (anonymous) |
| `GET /Home/Error` | generic error page (anonymous) |
| `GET /` | dashboard |
| `GET /Reports` | vehicle reports page |
| `GET /hubs/vehicles` | SignalR hub (`Snapshot`, `VehiclesUpdated`, `StatusUpdated`) |
| `GET /api/vehicles/latest?count=200` | current in-memory snapshot (fallback/initial load) |
| `GET /api/vehicles/status` | database/polling health |
| `GET /camera/status` | camera state without credentials |
| `POST /camera/reconnect` | request an immediate camera reconnect (antiforgery protected) |
| `GET /camera/hls/index.m3u8` | live HLS playlist |
| `GET /camera/hls/{segment}.ts` | live HLS segment |

## Operational notes

- The web app never calculates or assigns crime codes; it only reads
  `Vehicles.CrimeCodes` and classifies it with the configured speed/weight codes.
- `PhotoId` is not a column on `dbo.Vehicles` (`CameraPhotos.Id` is a separate
  table), so the grid uses the actual `Vehicles.Id` instead of inventing a field.
- If the database is unavailable, the poller logs the transition and retries
  every second; the rest of the dashboard stays available.
- The camera pipeline runs independently of the database poller, so camera
  problems cannot block vehicle updates.
