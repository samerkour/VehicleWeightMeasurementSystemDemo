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

`appsettings.json` contains the non-secret defaults. It uses the same connection
string convention as the WinForms application:

```json
"ConnectionStrings": {
  "DefaultConnection": "Server=.;Database=VehicleWeightDB;Trusted_Connection=True;TrustServerCertificate=True;"
}
```

### Camera password (never committed)

The committed configuration has an empty `Camera:Password`. Supply the secret in
one of these ways:

```powershell
# User Secrets (recommended for local development)
dotnet user-secrets set "Camera:Password" "your-camera-password" --project VehicleWeightMeasurementSystem.Web

# Environment variable (recommended for a service / IIS)
setx Camera__Password "your-camera-password"
```

An optional `appsettings.Local.json` is also supported and is git-ignored. The
password is only used to build the RTSP URI on the server. It is not rendered in
HTML, is not part of any HTTP response, and is not written to logs. RTSP
credentials are URL-encoded (including `@`) with `Uri.EscapeDataString`.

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
through `/camera/hls/{name}` with path-traversal protection. The directory and
`appsettings.Local.json` are git-ignored.

## Run

```powershell
dotnet run --project VehicleWeightMeasurementSystem.Web
```

The development profile listens on `http://localhost:5080`.

## HTTP endpoints

| Endpoint | Purpose |
| --- | --- |
| `GET /` | dashboard |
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
