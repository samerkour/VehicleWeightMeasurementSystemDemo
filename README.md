# Vehicle Weight Measurement System

A Windows-based Weigh-In-Motion (WIM) solution for capturing vehicle passes, calculating vehicle class and violation fields, storing them in SQL Server, monitoring them in a web dashboard, and synchronizing records with the Rahdari/ITS central service.

The repository contains a multi-project solution (`VehicleWeightMeasurementSystemDemo.slnx`) and supporting database scripts and documentation. The detailed vehicle-classification reference is in [`VehicleWeightMeasurementSystemDemo/README.md`](VehicleWeightMeasurementSystemDemo/README.md). The Web project also has a supplemental [`VehicleWeightMeasurementSystem.Web/README.md`](VehicleWeightMeasurementSystem.Web/README.md); where that file differs from the current source or configuration, this root document follows the source.

---

## 1. Solution overview

- **Solution file:** `VehicleWeightMeasurementSystemDemo.slnx` (XML solution format; no `.sln` file is present).
- **Projects in the solution:** 7.
- **Verified build environment:** .NET SDK `10.0.103` on Windows; most projects target Windows/WinForms or `net10.0`.
- **Database:** SQL Server database `VehicleWeightDB` with tables under `dbo` and a read/sync view `dbo.vw_CameraFullData`.
- **Documentation-only note:** This README documents the existing repository. It does not change business logic, authentication behavior, schema, or configuration files.

### Projects actually present in the solution

| Project | Type / SDK | Target framework(s) | Responsibility | Dependencies |
|---|---|---|---|---|
| `ModernPersianDateTimePicker` | C# class library / WinForms control | `net48;net8.0-windows;net9.0-windows;net10.0-windows` | Reusable Jalali/Persian date and time picker control (`ModernPersianDateTimePicker` class, calendar popup, Persian date conversion and SQL date-filter helpers). | No project references. For `net48`: `Microsoft.NETFramework.ReferenceAssemblies` 1.0.3, `System.ValueTuple` 4.5.0. |
| `RmtoSync` | Worker SDK + `WinExe` + WinForms | `net10.0-windows` (x64 target) | Queue synchronizer for Rahdari/ITS. Reads pending rows from `dbo.vw_CameraFullData` / `dbo.CameraPhotos`, builds TTO payloads and images, sends via Rahdari SOAP/HTTP, and updates queue/retry/ack fields. Includes GUI and headless modes. | `Microsoft.EntityFrameworkCore.SqlServer` 10.0.10, `Microsoft.Extensions.Http` 10.0.0, `Microsoft.Extensions.Hosting.WindowsServices` 10.0.0, Serilog hosting/console/file/MSSqlServer sinks. No project references. |
| `RmtoSync.Tests` | xUnit test project | `net10.0-windows` | Automated tests for class mapping, queue/retry/batch recovery, speed normalization, schema alignment, payload ordering, and status behavior. | Project reference to `RmtoSync`; `Microsoft.NET.Test.Sdk` 17.11.1, xUnit 2.9.2, xUnit VS runner 2.8.2. |
| `SetupLauncher` | WinForms launcher / `WinExe` | `net10.0-windows7.0` (`win-x64`, self-contained single-file settings) | Small launcher UI that locates `setup.cmd`, `Apps\VehicleWeightMeasurementSystemSetup.exe`, `Apps\RmtoSyncSetup.exe`, and `Help.pdf` relative to its base directory; setup/installer launches request elevation via `runas`, while Help opens through the shell. | No package or project references. |
| `VehicleWeightMeasurementSystemDemo` | WinForms `WinExe` | `net10.0-windows10.0.19041.0` | WIM station application: serial frame capture, snapshot camera watcher, SATPA plate recognition integration, classification/violation evaluation, SQL Server persistence, reports, and runtime settings forms. | Project reference to `ModernPersianDateTimePicker`; ClosedXML 0.105.1; EF Core/SqlServer/Tools 10.0.10; `Microsoft.Extensions.Hosting` 10.0.10; Serilog 4.4.0, Serilog.Extensions.Hosting 10.0.0, file/MSSqlServer sinks; `System.IO.Ports` 10.0.10. |
| `VehicleWeightMeasurementSystem.Web` | ASP.NET Core Web SDK / MVC | `net10.0` | Read-only monitoring dashboard, REST APIs, reports/Excel export, SignalR live updates, Hikvision RTSP-to-HLS camera view, and cookie-based login/authentication. | ClosedXML 0.105.1; `Microsoft.EntityFrameworkCore.SqlServer` 10.0.15; Serilog 4.4.0, Serilog.Extensions.Hosting 10.0.0, Serilog.Sinks.File 7.0.0. No project references. |
| `VehicleWeightMeasurementSystem.Web.Tests` | xUnit test project | `net10.0` | Automated tests for monitoring queries, dashboard/axle queries, API controllers, image service, cache, reports/Excel export, and Persian plate helpers. | Project reference to Web; `Microsoft.NET.Test.Sdk` 17.11.1, xUnit 2.9.2, xUnit VS runner 2.8.2, `Microsoft.EntityFrameworkCore.Sqlite` 10.0.15. |

### On-disk items that are not solution projects

- `VehicleWeightMeasurementSystemDemo.Tests/VehicleWeightMeasurementSystemDemo.Tests.csproj` exists and references the Demo project, but it is **not listed** in `VehicleWeightMeasurementSystemDemo.slnx`. Run it by project path.
- `VehicleWeightMeasurementSystem.Core/` and `Farasoo.AppGuard/` exist on disk but contain no `.csproj` or source project and are **not** solution projects.
- `.github/` has no workflow files in the current tree; no CI pipeline is defined there.

---

## 2. Architecture and data flow

```mermaid
flowchart LR
    subgraph Field["Field / Station"]
        WIM["WIM serial device"] -->|"serial frame"| Demo["VehicleWeightMeasurementSystemDemo<br/>WinForms WIM app"]
        SnapCam["Snapshot camera"] -->|"JPEG snapshots"| Demo
        Plate["SATPA plate recognition"] --> Demo
    end

    Demo -->|"EF Core migrations and writes"| DB[("SQL Server<br/>VehicleWeightDB")]
    Demo -->|"plate crops"| Images["Local image folders"]

    DB -->|"monitoring queries"| Web["VehicleWeightMeasurementSystem.Web<br/>ASP.NET Core MVC"]
    DB -->|"queue view and retry state"| RMTO["RmtoSync<br/>Rahdari synchronizer"]
    RMTO -->|"SOAP / HTTP"| ITS["Rahdari / ITS service"]

    Web -->|"MVC, REST, SignalR"| Browser["Operator browser"]
    RTSP["Hikvision RTSP camera"] -->|"FFmpeg HLS"| Web

    Picker["ModernPersianDateTimePicker"] -.->|"project reference"| Demo
```

### Component flow

1. **Capture and classification — `VehicleWeightMeasurementSystemDemo`**
   - Reads WIM frames from the configured serial port (`SerialPort` settings).
   - Parses six axle records and raw total weight, waits for a snapshot image, and optionally runs SATPA plate recognition.
   - Applies `WeightSettings:Alpha` through `VehicleWeightCalibration.Apply`, classifies deterministically by axle count, ordered consecutive axle distances, and total weight filtered against the existing configured `MaxAllowedWeightByClass` limits (no duplicated/hardcoded thresholds), calculates compliance/violation fields, and persists `Vehicles`, `Axles`, and `CameraPhotos` in one transaction. Results carry an explicit status (`Success`, `Ambiguous`, `Unclassified`, `InvalidInput`, `MissingAxleDistance`, `WeightLimitExceeded`, `UnsupportedAxleCount`, `MissingWeightConfiguration`); non-unique, weight-ineligible, or failed classifications remain unclassified (`VehicleClass = null`). Persisted first-axle `Distance = 0` is stored as `NULL` by existing persistence and is reported as `MissingAxleDistance` without conversion or guessing.
   - Applies EF Core migrations at startup (`Program.cs:40-51`). If the database is unavailable at startup, it continues with file logging and later database operations can fail.
   - Runtime forms edit the deployed output `appsettings.json` under `AppContext.BaseDirectory`; classification settings are reloaded into the running app for subsequent passes.
   - See [`VehicleWeightMeasurementSystemDemo/README.md`](VehicleWeightMeasurementSystemDemo/README.md) for the 14-class distance reference table, distance semantics, maximum-weight eligibility filtering, explicit result statuses, missing-distance handling and acquisition investigation, ambiguity/validation behavior, compliance limits, and legacy configuration notes.

2. **Storage — SQL Server `VehicleWeightDB`**
   - Authoritative tables: `dbo.Lines`, `dbo.Vehicles`, `dbo.Axles`, `dbo.CameraPhotos`, `dbo.Logs`.
   - `dbo.vw_CameraFullData` joins vehicle, latest photo/camera data and pivoted axle weights for monitoring/sync consumers.

3. **Monitoring — `VehicleWeightMeasurementSystem.Web`**
   - Read-only ASP.NET Core MVC application using a separate no-tracking `MonitoringDbContext`.
   - Polls the database on a background cadence (`Monitoring:PollIntervalMs`, default 5000 ms), maintains an in-memory cache, exposes dashboard/API endpoints, pushes updates over SignalR at `/hubs/vehicles`, serves reports/Excel exports, and provides a camera page using FFmpeg to turn Hikvision RTSP into browser-playable HLS.
   - All endpoints require authentication by default except explicitly anonymous login/error/access-denied paths. Login uses cookie authentication and an ASP.NET Core Identity password hash.

4. **Rahdari synchronization — `RmtoSync`**
   - Reads pending records from `dbo.vw_CameraFullData` and updates queue/retry/ack fields on `dbo.CameraPhotos` (it does not own WIM classification).
   - Resolves the 14-class code from `CarClass13`/`VehicleClass`, maps it to the two-value Rahdari `vEHICLECLASS` (`1–3` light → `1`, `4–14` heavy → `2`), maps speed/weight/crime fields, sends TTO metadata and images, and tracks attempts, abandonment, expiry, and completion.
   - Enforces a single running instance with mutex `Global\RmtoSync.SingleInstance`.
   - Headless execution (`--service`, `--console`, or non-interactive without `--gui`) runs a bounded one-shot sync (`HostBootstrap.RunAsync`, up to 20 cycles, stopping when a cycle sends nothing or no pending queue remains) and exits with `0` when drained, `2` when the queue still has pending work, or `1` on fatal error. Normal interactive GUI mode can auto-start synchronization when `RmtoSync:AutoStartServiceOnLaunch` is true.
   - Validates the EF model against the database schema at startup; schema mismatches are logged with the remediation script `Database/AlignCameraPhotoSchema.sql`.

5. **Launcher and shared control**
   - `SetupLauncher` provides a simple Windows launcher for SQL setup, the two installers, and help.
   - `ModernPersianDateTimePicker` supplies Jalali date/time input used by the WinForms application and its reports/settings.

### Key source entry points

| Area | Source |
|---|---|
| Demo startup, DI, migrations | `VehicleWeightMeasurementSystemDemo/Program.cs` |
| Demo serial/frame handler and comprehensive fields | `VehicleWeightMeasurementSystemDemo/MainForm.cs:643-786` |
| Demo classification | `VehicleWeightMeasurementSystemDemo/Domain/Services/VehicleClassifier.cs` |
| Demo persistence | `VehicleWeightMeasurementSystemDemo/Infrastructure/Persistence/SqlRepository.cs` |
| Web startup, auth, middleware, endpoints | `VehicleWeightMeasurementSystem.Web/Program.cs` |
| Web login controller | `VehicleWeightMeasurementSystem.Web/Controllers/AccountController.cs` |
| Web dashboard polling | `VehicleWeightMeasurementSystem.Web/Services/VehiclePollingService.cs` |
| RmtoSync startup/headless behavior | `RmtoSync/HostBootstrap.cs`, `RmtoSync/Program.cs` |
| RmtoSync payload/class mapping | `RmtoSync/Services/TtoPayloadFactory.cs`, `RmtoSync/Its/VehicleClass14Catalog.cs` |
| RmtoSync queue/state access | `RmtoSync/Data/Repositories.cs`, `RmtoSync/Data/RmtoSyncDbContext.cs` |

---

## 3. Database

### 3.1 Tables and view

| Object | Purpose and key relationships |
|---|---|
| `dbo.Lines` | Weighing lanes/stations. Fields include `Id`, unique `LineCode`, `LineName`, `IsActive` (default `true`), `CreatedAt` (default `GETDATE()`). Seed data includes lines `L1`–`L4`. |
| `dbo.Vehicles` | One row per captured pass. Key fields include `Id`, `Timestamp`, `PlateNumber`, `Speed`, `AverageSpeed`, `AxleCount`, `TotalWeight` (calibrated), `ADC1`–`ADC4`, `LineId` (FK to `Lines`, `ON DELETE RESTRICT`), `PlateConfidence`, `PlateReadStatus`, `PlateReadAt`, `Allowed`, `WrongDirection`, `VehicleClass`, `MaxAllowedWeightForClass`, `MaxAllowedSpeedForClass`, `Longitude`, `Latitude`, `VehicleLen`, `TotalOverWeight`, `SpeedType`, `CrimeCodes`, `HeadGap`, `Gap`, and `WimRawLine`. Indexed on `Timestamp` and `LineId`. |
| `dbo.Axles` | Per-axle records. Fields include `Id`, `VehicleId` (FK to `Vehicles`, `ON DELETE CASCADE`), `AxleIndex`, `Weight`, `TimeMs`, `Distance`, `LengthToNext`, `IsOverweight`. Indexed on `VehicleId`. |
| `dbo.CameraPhotos` | Pass photo and synchronization queue row. Fields include `Id` (`bigint`), nullable `VehicleId` (FK to `Vehicles`, `ON DELETE SET NULL`), file metadata (`FileName`, `RelativePath`, `FullPath`, `FileSizeBytes`, `FileHash`, `CapturedAt`, `ImportedAt`), plate data (`PlateP1`–`PlateP4`, `PlateBoxLeft/Top/Width/Height`, `PlateFileName`, `PlateRelativePath`, `PlateFullPath`), queue/retry state (`TerminalSent`, `TerminalSentAt`, `TerminalTtoRegistered`, `TerminalTtoRegisteredAt`, `TerminalImageExpired`, `TerminalImageExpiredAt`, `TerminalImageDeadlineAt`, `TerminalSendAttempts`, `TerminalLastAttemptAt`, `TerminalAbandoned`, `TerminalLastError`, `TerminalPassInfoId`, `TerminalPackId`, `PassInfoId`, `PreviousDeviceCode`), and extra measurement/length fields (`LengthAxles12`–`LengthAxlesMoreThan8`, `TotalWeightA/B/C`). |
| `dbo.Logs` | Serilog SQL sink / application log table (created by migration and usable with `AutoCreateSqlTable` when SQL logging is enabled). Fields: `Id`, `Message`, `MessageTemplate`, `Level`, `TimeStamp`, `Exception`, `Properties`, `LogEvent`. |
| `dbo.vw_CameraFullData` | View joining `Vehicles` (left join `CameraPhotos`, left join `Axles`) and grouping/pivoting axle weights `AxleWeight1`–`AxleWeight9`. Exposes the vehicle fields plus photo/queue fields; aliases `v.VehicleClass AS CarClass13` and `v.PlateConfidence AS OcrScore`; aliases `v.VehicleLen AS FirstToLastAxlesLen`. Used by `RmtoSync` as its queue/model source. |

### 3.2 Migrations and schema management

- Demo migration chain (`VehicleWeightMeasurementSystemDemo/Migrations/`):
  - `20260811094010_InitialCreate`
  - `20260811101610_AddLogsTable`
  - `20260811103014_ModelChanges`
  - `20260811114942_AddCameraFullDataView`
  - `20260811132249_MakeTerminalLastErrorNullable`
  - `20260824081835_AddPlateImageFileFields`
  - `20260824120000_UpdateCameraFullViewPlatePaths`
  - `20260826124644_RemovePreviousDeviceCodeFromCameraPhotos`
  - `20260826130000_DropCameraPhotosRedundantColumns`
  - `20260826140000_MoveSpeedTypeCrimeCodesHeadGapGapToVehicles`
  - `20260923114724_AddMaxAllowedLimitsToVehicles`
  - `20260926074607_AddMaxAllowedLimitsToCameraFullDataView`
  - `20260930073206_AddSendAttemptTracking`
  - `20260930091208_AddMissingCameraPhotoColumns`
- The Demo application applies pending migrations at startup (`db.Database.Migrate()`), including seed data and view updates. Web and RmtoSync do not run migrations.
- For databases that were not carried through the full migration chain, `Database/AlignCameraPhotoSchema.sql` is an idempotent, additive schema/view alignment script (SQL Server 2016 SP1+; uses `CREATE OR ALTER VIEW`). RmtoSync's schema validator recommends this script when columns/objects are missing.
- Operational helper scripts in `Database/`:
  - `AlignCameraPhotoSchema.sql` — aligns `CameraPhotos`/`Vehicles` columns and rebuilds `vw_CameraFullData` plus queue index.
  - `RecalculateCrimeCodes.sql` — recalculates class, limits, overweight, crime codes, and allowed flags for existing rows using stored calibrated `TotalWeight`; **dry-run by default** (`@DryRun=1`), requires `@DryRun=0` to update. **Review before use:** its embedded class logic is legacy weight-based and does not implement the current distance-based 14-class classifier, and its weight rule still includes an extra bus floor (`classes 5–6` also require `TotalWeight > 20,000 kg`) that is not in the current `VehicleComplianceService` (which applies the same strict `> 110%` rule to all classes `4–14`).
  - `RecoverAbandonedBatchSends.sql` — requeues eligible rows abandoned after uncertain batch-send outcomes; dry-run by default and limited to recent, usable-plate records.
  - `RecoverSpeedValidationAbandoned.sql` — requeues eligible rows abandoned due to zero-speed validation; dry-run by default and limited to recent, usable-plate records.

> **Verification note:** The schema above is derived from the EF configurations, migrations, and SQL scripts in the repository. No live database was modified or queried while writing this documentation.

---

## 4. Configuration and secrets

### 4.1 Secret-handling warning

The repository's committed configuration files currently contain real-looking connection strings, camera credentials, and (in `RmtoSync`) Rahdari credentials. **This README intentionally does not reproduce those values.** Treat them as exposed: rotate the credentials and move real values to User Secrets/environment variables/secure deployment configuration. Never commit passwords, API keys, connection-string passwords, camera passwords, or reusable production credentials.

Use placeholders in examples and templates:

```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=<sql-host>;Database=VehicleWeightDB;User ID=<sql-user>;Password=<sql-password>;Encrypt=True;TrustServerCertificate=True;Connect Timeout=120;"
  },
  "Camera": {
    "Host": "<camera-host>",
    "UserName": "<camera-user>",
    "Password": "<camera-password>"
  }
}
```

### 4.2 Project configuration sources

| Project | Configuration loading and override behavior |
|---|---|
| `VehicleWeightMeasurementSystemDemo` | Loads `appsettings.json` from `AppContext.BaseDirectory` (the project copies its `appsettings.json` to output). Settings forms rewrite sections in that deployed output file. There is no User Secrets branch in `Program.cs`; protect the deployed config file and do not commit real secrets. |
| `VehicleWeightMeasurementSystem.Web` | Clears default configuration sources. In **Development** loads `appsettings.json` from the content root plus optional User Secrets (`UserSecretsId` configured in the csproj). In **Production** loads only `appsettings.Production.json` (required). Any other `ASPNETCORE_ENVIRONMENT` value throws at startup. Environment variables and command-line arguments are added last and override the JSON/User Secrets. |
| `RmtoSync` | Clears default sources and loads `appsettings.json` from `AppContext.BaseDirectory` (required), optional `appsettings.{Environment}.json`, environment variables, then command-line arguments. The project has a `UserSecretsId`, but `HostBootstrap` does not call `AddUserSecrets`; use deployed JSON, environment variables, or command-line overrides. |

### 4.3 Important configuration sections

| Section / key | Used by | Notes |
|---|---|---|
| `ConnectionStrings:DefaultConnection` | Demo, Web, RmtoSync | SQL Server connection to `VehicleWeightDB`. Use placeholders/password from secure storage. |
| `Hosting:UseHttps` | Web | Required boolean. `true` sets cookie `SecurePolicy=Always` and enables HTTPS redirection/HSTS in non-Development; `false` sets `SecurePolicy=None`. The committed files set it to `false`; use `true` with HTTPS in a secure deployment. |
| `Authentication:*` | Web | Username, Identity password hash, cookie lifetime, remember-me days, sliding expiration, login attempts per minute. See Section 5. |
| `VehicleClassification:*` | Demo | Classification/compliance `MaxAllowedWeightByClass` limits (also used to filter classification candidates), speed limits, crime codes, legacy thresholds/rules; see Demo README. |
| `WeightSettings:Alpha`, `AxleSettings:Alpha` | Demo | Weight calibration factor (default `1.5`) and stored distance factor (default `1.0`). See Demo README for exact application. |
| `SerialPort:*` | Demo | COM port, baud rate, parity, data bits, stop bits, enabled flag. Use placeholders for station-specific values. |
| `SnapshotCamera:*`, `OverviewCamera:*` | Demo | Snapshot folder/watcher behavior and overview camera credentials/URL. Treat camera passwords as secrets. |
| `RmtoSync:*` | RmtoSync | Polling/batch/attempt/timeout/concurrency/auto-start/image fallback settings. |
| `Rahdari:*` | RmtoSync | Service URL, credentials, device/system/company/reserved codes, station label, class defaults, speed/weight thresholds, ANPR-only mode, image window, health check. Use placeholders for credentials/codes. |
| `Monitoring:*` | Web | Poll interval, snapshot/recent window, cache, new-row limit, command timeout. |
| `VehicleImages:*` | Web | Allowed image roots and maximum image size for the image endpoint. |
| `Reporting:*` | Web | Time zone, page sizes, max export rows, report timeout. |
| `Camera:*` | Web | Hikvision RTSP host/path/port/stream/FFmpeg/HLS/transcode/reconnect settings. Camera credentials are secrets. |
| `Serilog:*` / `Logging:LogLevel:*` | All | Log levels and rolling-file paths/retention. Database logging availability is checked/guarded at startup. |

### 4.4 Example secure Web configuration workflow

For Web development, create local secrets outside version control (placeholder values only):

```powershell
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=<sql-host>;Database=VehicleWeightDB;User ID=<sql-user>;Password=<sql-password>;Encrypt=True;TrustServerCertificate=True;" --project VehicleWeightMeasurementSystem.Web
dotnet user-secrets set "Authentication:Username" "<web-username>" --project VehicleWeightMeasurementSystem.Web
dotnet user-secrets set "Authentication:PasswordHash" "<aspnet-core-identity-password-hash>" --project VehicleWeightMeasurementSystem.Web
dotnet user-secrets set "Camera:Password" "<camera-password>" --project VehicleWeightMeasurementSystem.Web
```

For production, provide values through environment variables (for example `ConnectionStrings__DefaultConnection`, `Authentication__Username`, `Authentication__PasswordHash`, `Hosting__UseHttps`, `Camera__Password`) or command-line configuration. `ASPNETCORE_ENVIRONMENT=Production` selects `appsettings.Production.json`; it must exist and contain valid base settings.

---

## 5. Web login and authentication

The Web application uses ASP.NET Core cookie authentication with a single configured local user and an ASP.NET Core Identity password hash. There is no self-registration, no user database, and no account-creation endpoint in this project.

### 5.1 Routes and behavior

| Route | Method | Behavior |
|---|---|---|
| `/Account/Login` | `GET` | `[AllowAnonymous]`; if already authenticated, redirects to `Home/Index`; sets no-store headers; validates `returnUrl` as local; renders login form with antiforgery token. |
| `/Account/Login` | `POST` | `[AllowAnonymous]`, `[ValidateAntiForgeryToken]`, login rate-limit policy. Validates form, verifies password hash and normalized username, issues auth cookie on success, redirects to a validated local `returnUrl` or `Home/Index`. |
| `/Account/Logout` | `POST` | Requires authentication by the fallback policy and antiforgery validation; signs out the cookie and redirects to `Login`. There is no GET logout endpoint. |
| `/Account/AccessDenied` | `GET` | `[AllowAnonymous]` access-denied page with no-store headers. |

Login form fields are `Username`, `Password`, `RememberMe`, and hidden `ReturnUrl`. Model validation requires both fields and limits username to 128 characters and password to 256 characters. The POST trims the submitted username; usernames are compared after normalization: `Trim()`, Unicode `FormKC`, lowercase invariant, then ordinal comparison (`AuthenticationSettings.NormalizeUsername`). The display claim uses the configured username trimmed; the identifier claim uses the normalized username.

On a username/password mismatch or invalid configured password hash, the page shows the same generic Persian error message:

`نام کاربری یا رمز عبور نادرست است.`

Form validation failures (for example, an empty required field or an over-length value) return the form with the model validation messages and an empty password field. No credentials are logged or echoed back. A malformed configured hash raises `FormatException`, which is logged as an error and returns the same generic failure message rather than crashing the request.

### 5.2 Password hash verification

- Service: `Microsoft.AspNetCore.Identity.PasswordHasher<object>` registered as a singleton; verification calls `VerifyHashedPassword(settings, settings.PasswordHash, model.Password)`.
- Format of the committed Web `PasswordHash`: ASP.NET Core Identity **V3** format. Parsed header parameters are:
  - format marker: `1`
  - PRF: `2` → **PBKDF2-HMAC-SHA512**
  - iteration count: `100000`
  - salt length: `16` bytes
  - subkey length: `32` bytes
  - total encoded hash payload: `61` bytes (header + salt + subkey)
- The committed hash value itself is **not** reproduced here and is not a password; a PBKDF2 hash is not reversible into plaintext. The login controller only checks whether the verification result equals `Failed`; it does not rehash or upgrade the configured hash when `SuccessRehashNeeded` would be returned.
- To create a replacement hash for a new deployment, generate it with the same hasher and store the resulting encoded string in `Authentication:PasswordHash` through secure configuration:

```csharp
using Microsoft.AspNetCore.Identity;

var hasher = new PasswordHasher<object>();
string encodedHash = hasher.HashPassword(new object(), "<new-password>");
// Put encodedHash into Authentication:PasswordHash; never store <new-password> itself.
```

### 5.3 Cookie, authorization, antiforgery, and rate limiting

- **Authentication scheme:** cookie authentication; default authenticate/challenge/sign-in schemes are the cookie scheme.
- **Cookie name:** `.VehicleWeightMeasurementSystem.Auth`; `HttpOnly=true`, `IsEssential=true`, `SameSite=Lax`, `Path=/`.
- **Secure policy:** `Always` when `Hosting:UseHttps` is `true`; `None` when `false`. Set `Hosting:UseHttps=true` behind HTTPS for production.
- **Lifetime:** `ExpireTimeSpan = Authentication:CookieExpirationMinutes` (default `480` minutes), sliding expiration controlled by `Authentication:SlidingExpiration` (default `true`). Normal login is non-persistent unless `RememberMe` is checked; remember-me sets a persistent ticket expiring after `RememberMeDays` (default `30` days).
- **Paths:** login `/Account/Login`, logout `/Account/Logout`, access denied `/Account/AccessDenied`, return URL parameter `returnUrl`.
- **Claims issued:** `ClaimTypes.Name` (configured username trimmed) and `ClaimTypes.NameIdentifier` (normalized username).
- **Authorization default:** a fallback policy requires an authenticated user for all endpoints. Anonymous access is limited to explicit `[AllowAnonymous]` paths such as login, access denied, and the Web error page; static files are served before authentication. The SignalR hub `/hubs/vehicles` additionally calls `.RequireAuthorization()`.
- **401/403 behavior:** browser navigation is redirected to login/access-denied. Requests to `/api`, `/hubs`, `/camera`, or requests with `X-Requested-With: XMLHttpRequest` receive JSON instead: `401 {"error":"Authentication required."}` or `403 {"error":"Access denied."}`, both with no-store headers.
- **Antiforgery:** cookie name `.VehicleWeightMeasurementSystem.Antiforgery`; `HttpOnly=true`, `IsEssential=true`, `SameSite=Lax`, same secure policy as auth cookie. MVC adds `AutoValidateAntiforgeryTokenAttribute` for unsafe requests by default, and login/logout POST actions validate tokens.
- **Login rate limiting:** the `POST /Account/Login` endpoint uses a fixed per-client-IP window of 1 minute, `PermitLimit = Authentication:LoginAttemptsPerMinute` (default `5`), queue limit `0`. Rejections return HTTP `429 Too Many Requests` with a no-store HTML response and `Retry-After: 60`.
- **Settings validation at startup:** `Authentication:Username` and `Authentication:PasswordHash` must be non-empty; `CookieExpirationMinutes` must be `1..10080`; `RememberMeDays` must be `1..3650`; `LoginAttemptsPerMinute` must be `1..100`. `Hosting:UseHttps` must be present.

### 5.4 Development/test login credentials status

- The committed Web configuration sets `Authentication:Username` to `Police`. This username is verifiable in the repository, but **no plaintext password is stored in the repository or was verified during this review**.
- The committed value in `Authentication:PasswordHash` is an Identity hash (parameters above); it is not a password and is not documented as one.
- Therefore **no complete safe development/test login credential is documented here**. No account was created, reset, or guessed. For local use, configure your own username and generated hash through User Secrets or environment variables as shown above.
- If the password for the committed hash is unknown, replace both `Authentication:Username` and `Authentication:PasswordHash` in your local/secure configuration.

---

## 6. Setup, build, run, and test

### 6.1 Prerequisites

- Windows environment (WinForms projects, `net*-windows` targets, and the `.slnx` solution).
- .NET SDK 10.x (verified with SDK `10.0.103`); for `ModernPersianDateTimePicker` multi-targeting, its `net48` target uses reference assemblies and Windows targeting is enabled.
- SQL Server instance with a database named `VehicleWeightDB` (or update the connection string). The Demo startup migration needs permission to create/alter the database schema; alternatively apply the schema/migrations with suitable tooling before first capture.
- Optional for runtime/hardware use: WIM serial device, snapshot folder/camera, SATPA native dependency, overview/Hikvision cameras, FFmpeg on `PATH` (or configured `Camera:FfmpegPath`) for Web HLS, and network access to the configured Rahdari service.
- Do not commit real credentials. Configure local secrets as described in Section 4.

### 6.2 Restore and build

```powershell
# From the repository root
dotnet restore VehicleWeightMeasurementSystemDemo.slnx
dotnet build VehicleWeightMeasurementSystemDemo.slnx -c Debug
```

`VehicleWeightMeasurementSystemDemo.Tests` is not in the `.slnx`; build/test it explicitly:

```powershell
dotnet test VehicleWeightMeasurementSystemDemo.Tests/VehicleWeightMeasurementSystemDemo.Tests.csproj
```

Build individual projects when needed:

```powershell
dotnet build VehicleWeightMeasurementSystemDemo/VehicleWeightMeasurementSystemDemo.csproj
dotnet build VehicleWeightMeasurementSystem.Web/VehicleWeightMeasurementSystem.Web.csproj
dotnet build RmtoSync/RmtoSync.csproj
dotnet build SetupLauncher/SetupLauncher.csproj
```

### 6.3 Run the applications

```powershell
# WIM capture/classification WinForms app (configure SQL, serial, and camera settings first)
dotnet run --project VehicleWeightMeasurementSystemDemo/VehicleWeightMeasurementSystemDemo.csproj

# Web monitoring app (Development launch profile uses http://localhost:5080)
dotnet run --project VehicleWeightMeasurementSystem.Web/VehicleWeightMeasurementSystem.Web.csproj

# RmtoSync GUI
dotnet run --project RmtoSync/RmtoSync.csproj -- --gui

# RmtoSync headless one-shot cycles (logs to console/file and exits 0/2/1)
dotnet run --project RmtoSync/RmtoSync.csproj -- --console
# or: dotnet run --project RmtoSync/RmtoSync.csproj -- --service
```

- Web Development environment is selected by `VehicleWeightMeasurementSystem.Web/Properties/launchSettings.json` (`ASPNETCORE_ENVIRONMENT=Development`, application URL `http://localhost:5080`). For production, set `ASPNETCORE_ENVIRONMENT=Production` and ensure `appsettings.Production.json` exists with secure overrides supplied externally.
- RmtoSync expects its `appsettings.json` in the output/base directory (the project copies it with `PreserveNewest`). The GUI starts background synchronization if `AutoStartServiceOnLaunch` is true; headless/console mode is bounded as described in Section 2. Only one instance can run at a time.
- On a new database, Demo startup migrations create/update tables, seed data, and `vw_CameraFullData`. For an existing database that lacks expected objects or columns, run `Database/AlignCameraPhotoSchema.sql` after review/backup; RmtoSync's startup schema validator reports missing objects/columns and points to that script.
- `SetupLauncher` is a packaging/launcher UI; it expects `setup.cmd`, `Apps\VehicleWeightMeasurementSystemSetup.exe`, `Apps\RmtoSyncSetup.exe`, and `Help.pdf` next to the launcher in its deployed layout. The repository also contains Inno Setup scripts `VehicleWeightMeasurementSystem.iss` and `RmtoSync.iss` for installer packaging.

### 6.4 Automated tests

```powershell
# Tests included in the solution (RmtoSync.Tests and VehicleWeightMeasurementSystem.Web.Tests)
dotnet test VehicleWeightMeasurementSystemDemo.slnx

# Demo tests are on disk but not in the .slnx; run explicitly
dotnet test VehicleWeightMeasurementSystemDemo.Tests/VehicleWeightMeasurementSystemDemo.Tests.csproj
```

Test projects use xUnit with EF InMemory/SQLite fixtures for most tests. Some `RmtoSync.Tests` integration tests attempt a SQL Server connection using `RmtoSync/appsettings.json` and report `SKIPPED` when the database is unavailable. See the Demo README for classification/calibration test names and cases.

---

## 7. Verification notes and limitations

- **Classification and auth source references verified:** Demo classification was traced through `VehicleParser`, `DistanceCalculator`, `VehicleWeightCalibration`, `VehicleClassificationRules`, `VehicleClassificationResult`, `VehicleClassifier`, `VehicleComplianceService`, `VehicleViolationEvaluator`, `MainForm`, `SqlRepository`, settings classes/forms, and Demo tests. Web auth was traced through `Program.cs`, `AccountController`, `AuthenticationSettings`, `Login.cshtml`, `LoginRateLimitResponse`, and cookie/antiforgery/rate-limiter configuration.
- **No plaintext development password verified:** Only the configured username `Police` and the Identity V3 PBKDF2-HMAC-SHA512 hash parameters are documented; no plaintext password or reusable credential is claimed or invented.
- **Not executed during this documentation task:** live SQL Server migration/query execution, serial/camera/SATPA hardware integration, real Rahdari service calls, FFmpeg/HLS camera streaming, installer/SetupLauncher execution, and a fresh full build/test run were not performed here. Commands above are based on project files and the verified SDK.
- **Deployment topology is not in the repository:** production URL/TLS termination, certificate management, firewall rules, Windows service account, and ASP.NET Core Data Protection key persistence are deployment responsibilities and should be configured securely; setting `Hosting:UseHttps=true` alone requires an HTTPS endpoint/termination to be in place.
- **Existing Web README:** `VehicleWeightMeasurementSystem.Web/README.md` is supplemental; some statements there may lag current source/config. Treat the current source and this root README as the reference for project/auth/config facts documented here.
