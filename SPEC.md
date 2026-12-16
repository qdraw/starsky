# Starsky — Application Specification

## 1. Overview

Starsky is a self-hosted photo and video management system built on ASP.NET Core (.NET 10). It gives photographers complete ownership of their media library without cloud dependency.

**Core philosophy:** No lock-in. All metadata is written into the image files themselves (IPTC/XMP standards), so the database is purely an index — delete it and a full rescan reconstructs everything. Files remain compatible with Lightroom, Exiftool, Photoshop, and any other IPTC/XMP-aware tool.

**Target audience:** Individual photographers, small teams, and hobbyists who want a private, self-managed alternative to Google Photos or Apple Photos.

---

## 2. Architecture

### Layers

```
React PWA (clientapp/)
     │ REST API + WebSocket
     ▼
ASP.NET Core Web API (starsky/)
     │
     ├── starsky.feature.*   (domain logic per capability)
     ├── starsky.foundation.* (infrastructure: DB, storage, ExifTool, FFmpeg, etc.)
     └── starsky.*cli         (CLI entry points for offline/scheduled tasks)
```

### Front-end

- React Progressive Web App (TypeScript, Webpack)
- Mobile-responsive; works in any modern browser
- Real-time updates via WebSocket (no SignalR; custom middleware)
- Storybook component library

### Back-end

- ASP.NET Core, solution file: `starsky/starsky.sln`
- Serves REST API + React SPA static files
- Background services for sync, thumbnailing, cloud import, and queue processing
- Supports SQLite (default) and MariaDB as databases
- ExifTool (metadata read/write) and FFmpeg (video thumbnails) are downloaded automatically on first run

### Desktop

Two independent desktop shells:

| Shell | Technology | Platforms |
|---|---|---|
| Electron app (`starskydesktop/`) | Electron + TypeScript | Windows, macOS |
| WPF app (`windows/`) | WPF + WebView2 + .NET 10 | Windows only |

Both shells bundle the ASP.NET Core binary and run it as a child process on a free TCP port, then display the web UI inside a native browser control.

---

## 3. Deployment Modes

| Mode | Description |
|---|---|
| Docker / Docker Compose | Primary recommended path; image on Docker Hub and GHCR |
| Linux systemd | Background service via `starskymountwatchercli --install` |
| macOS launchd | Same CLI, platform-detected |
| Windows IIS / Windows Service | Standard .NET hosting |
| PM2 | Node.js process manager |
| Electron desktop | Bundled server + native window; no external setup required |
| WPF desktop (Windows) | Same bundled approach, WPF shell instead of Electron |
| Raspberry Pi / ARM | Cross-compiled ARM builds |

### Desktop Connection Modes

Both desktop apps support two connection modes, switchable in Settings:

- **Local** — starts the bundled `starsky.exe` on a free port; no login required (`NoAccountLocalhost = true`)
- **Remote** — connects to an existing Starsky server URL; full authentication applies

---

## 4. Authentication & Authorization

| Concern | Detail |
|---|---|
| Scheme | Cookie-based (`_id` cookie, HttpOnly, SameSite Strict) |
| CSRF | Antiforgery cookie `_af` + `X-XSRF-TOKEN` header on all mutating requests |
| Roles | `User` and `Administrator` per tenant, plus a global platform administrator (see [Multi-tenancy](#multi-tenancy)) |
| First account | Automatically assigned Administrator (configurable) |
| Registration | Closed after first user by default; `isAccountRegisterOpen` re-opens it |
| Desktop bypass | `NoAccountLocalhost = true` skips login for localhost connections |

---

## 5. Data Model

### Databases

- **SQLite** — default; file-based; suitable for single-instance
- **MariaDB 10.5.12+** — for multi-instance or production deployments
- MySQL 8 explicitly not supported

### Key Tables

| Table | Purpose |
|---|---|
| `FileIndexItem` | One row per indexed file: path, file hash, all IPTC/XMP fields (tags, title, description, GPS, ColorClass, datetime, camera EXIF) |
| `ImportIndexItem` | Import history with deduplication (24-hour window) |
| `ThumbnailItem` | Which thumbnail sizes exist for each file hash |
| `NotificationItem` | Server-to-client push notification queue |
| `QueueItem` | Background job queue (Database backend) |
| `GeoNameCity` | Offline reverse geocoding dataset |
| `SettingsItem` | Runtime key-value settings |
| `ApplicationUser` | User accounts with hashed password and role; global (one login for all tenants) |
| `TenantItem` | A tenant (library): id, state (active, disabled, deleting) and optional explicit folders |
| `UserRole` | Membership and role of a user per tenant |

Every table that holds library data (`FileIndexItem`, `ImportIndexItem`, `ThumbnailItem`, `NotificationItem`, `QueueItem`, `SettingsItem`, `UserRole`) has a `TenantId` column and an EF global query filter on it. `TenantId` is also a concurrency token, so a write that targets a row of another tenant fails. `GeoNameCity` and the user accounts are shared by all tenants.

### File Identity

Files are identified by two orthogonal keys:
- **Relative path** (from `StorageFolder`) — used for metadata, browsing, and all user-facing operations
- **File hash** (SHA256-derived) — used for thumbnail storage and deduplication; changing the file content changes the hash

---

## 6. Core Features

### Browse & Search

- Directory-tree browsing via `/api/index`
- Full-text metadata search: tags, title, description, city, country, ColorClass, date range, camera model
- Autocomplete tag suggestions (`/api/suggest`)
- Relative object navigation (next/prev within search results)
- Trash search

### Metadata

All metadata is stored in both the database and the image file (IPTC/XMP write-through):

| Field type | Fields |
|---|---|
| Textual | Tags (comma-separated), title, description |
| Classification | ColorClass (1–8 integer rating) |
| Location | GPS coordinates, city, state/province, country |
| Temporal | DateTime original, timezone correction |
| Camera | Make, model, aperture, shutter speed, ISO, focal length |

**Bulk editing:** Select multiple files → append or overwrite any metadata field in one operation. Search-and-replace within metadata fields.

### Import

Import pipeline resolves where each file should live based on configurable rules:

- Default pattern: `/yyyy/MM/yyyy_MM_dd*/yyyyMMdd_HHmmss_{filenamebase}.ext`
- Conditional overrides by image format (RAW, video, JPEG) or import origin (camera tag)
- EXIF datetime extraction; GPS from embedded data or matched GPX track
- XMP sidecar creation on import (configurable)
- Duplicate detection (hash + 24-hour dedup window)
- Optional backup copy to a separate folder
- Optional source file deletion after import (for mount-watcher mode)
- Auto ColorClass assignment rules on import

### Thumbnails

- Multi-size WebP output (small, medium, large)
- Sources (in priority order): embedded RAW preview, ImageSharp decoder, native QuickLook (macOS) / Windows Shell, FFmpeg (video)
- File-hash-based naming; regeneration is idempotent
- Background generation service with CPU usage cap (`CpuUsageMaxPercentage`)
- Pre-generation CLI (`starskythumbnailcli`)

### Geolocation

- Match GPX track timestamps to photo EXIF datetimes → write GPS coordinates to files
- Offline reverse geocoding (city/state/country) from downloaded geo dataset
- Nominatim online lookup (optional)
- Leaflet/OpenStreetMap map viewer in the UI
- Timezone detection by coordinates

### Stacks

Files sharing the same base name are grouped into a "stack" (e.g., `IMG_1234.CR2` + `IMG_1234.jpg`). Stacks are displayed as a single item in browse/search with the JPEG as the default face; all operations can target individual stack members or the whole stack.

### Realtime Updates

Custom WebSocket middleware pushes change notifications to all connected browser clients when:
- A file is imported, renamed, or deleted
- Metadata is updated
- A thumbnail is generated
- A background sync completes

No SignalR dependency; the WebSocket transport is built from raw ASP.NET Core middleware.

### Disk Watcher

`FileSystemWatcher` monitors `StorageFolder` for changes. On change detection (with 20-second dedup): metadata is re-read from the modified file and the database is updated. Configurable via `UseDiskWatcher` and `UseDiskWatcherIntervalInMilliseconds`.

### Synchronization

Compares the filesystem to the database:
- Detects new, moved, and deleted files
- Re-reads metadata for changed files (hash-based change detection)
- Filters via `SyncIgnore` list (e.g. `.stfolder`, `lost+found`)
- Runs on startup (`SyncOnStartup`) and on demand via `/api/synchronize` or `starskysynchronizecli`

### Export & Publish

**Export:** Server-side zip creation of selected files (originals or thumbnails), including XMP sidecars. Async creation, download when ready.

**HTML Publish:** Generate a static HTML website from selected photos:
- Configurable named publish profiles with ordered steps
- Watermarked image variants (size, quality, watermark position configurable)
- Razor-templated HTML pages
- MozJPEG optimization (optional; downloaded on first use)
- Profiles stored in `appsettings.json`

**Remote Publish:** Push publish output to an FTP server or local filesystem path. Configurable per `PublishProfilesRemote`.

### Rename

- Single file or folder rename via `/api/disk/rename`
- Batch rename by datetime pattern (e.g. `yyyyMMdd_HHmmss`) with preview before execution
- Error validation prevents overwrites and invalid names

### Timezone Correction

Batch-correct timestamps for files shot with a misconfigured camera clock:
- Fixed time offset (add/subtract hours/minutes/seconds)
- Full timezone conversion (e.g., "camera was set to UTC but shots were in Amsterdam")
- Preview before applying; optional filename rename to match corrected timestamp

### Trash

On macOS and Windows: uses OS system trash (reversible). On other platforms: applies `!delete!` tag to files (internal soft-delete). Configurable via `UseSystemTrash`. Permanent deletion available via `/api/delete`.

### Multi-tenancy

One installation serves several separate libraries (tenants), each with its own storage, thumbnails, temp folder, index, settings, notifications, queue and real-time messages. User documentation: `documentation/docs/features/multi-tenancy.md`.

- The default tenant is the installation as it was: existing folders and `/starsky/...` urls. Other tenants live under `/starsky/t/{id}/...` (web app, API, `/realtime`, `/mcp`)
- A user has one login and a role per tenant; a platform administrator creates, disables, deletes and purges tenants but gets no access to their photos
- Request flow: tenant resolution middleware (`404` for an unknown, disabled or invalid tenant) → membership check (`403` for a non-member) → scoped `ITenantContext` / `ITenantSettings`
- Background work runs per tenant: queue jobs run as the tenant that queued them (`BackgroundTaskQueueJob.TenantId`), periodic services use `TenantJobs.ForEachActiveTenantAsync`, and the process-wide services (tool downloads, geo dataset, update check) are global
- Caches are keyed per tenant (`TenantCacheKey.Prefix`)
- Command line tools take `--tenant {id}`; a full `--path` must be inside the storage of that tenant (or use `--subpath`)
- Demo mode only wipes the default tenant, and the tenants that are listed in `DemoTenantIds`

### Cloud Import

Dropbox integration (extensible to other providers):
- Configured via `CloudImport.Providers` in settings
- Scheduled automatic import; idempotent (dedup by source path + timestamp)
- Optional deletion from cloud after import

### Mount Watcher (`starskymountwatchercli`)

Long-running daemon that watches for USB/SD card mount events and auto-imports new photos. Installs as an OS service (launchd on macOS, systemd on Linux, Windows Service on Windows). Supports `--install`, `--uninstall`, and `--status` flags.

### Desktop Editor Integration

Open selected files in a configured external application (Lightroom, Preview, etc.) via `/api/desktop-editor/open`. Amount confirmation dialog prevents accidental bulk opens.

### Health & Diagnostics

| Endpoint | What it checks |
|---|---|
| `/api/health` | Basic liveness (returns 200) |
| `/api/health/details` | Disk space (≥10% free), path existence, DB connectivity, EF Core, temp folder |
| `/api/health/check-for-updates` | GitHub release comparison |
| `/api/health/version` | Version compatibility check (used by desktop apps on startup) |

---

## 7. API Reference Summary

All routes are prefixed `/api/`. Full REST API; JSON request/response bodies.

| Domain | Key routes |
|---|---|
| **Auth** | `GET /account/status`, `POST /account/login`, `POST /account/logout`, `POST /account/register`, `POST /account/change-secret` |
| **Browse** | `GET /index`, `GET /info` |
| **Search** | `GET /search`, `GET /suggest`, `GET /search/relative-objects`, `GET /search/trash` |
| **Metadata** | `POST /update`, `POST /replace`, `POST /meta-time-correct/timezone-*`, `POST /meta-time-correct/offset-*` |
| **Import** | `POST /import`, `POST /import/fromUrl`, `GET /import/history` |
| **Upload** | `POST /upload`, `POST /upload-sidecar` |
| **Thumbnails** | `GET /thumbnail/{f}`, `GET /thumbnail/small/{f}`, `GET /thumbnail/zoom/{f}@{z}`, `POST /thumbnail-generation` |
| **Download** | `GET /download-photo`, `GET /download-sidecar` |
| **Export** | `POST /export/create-zip`, `GET /export/zip/{f}.zip` |
| **Geo** | `POST /geo/sync`, `GET /geo-reverse-lookup`, `GET /geo-location-name/city` |
| **Files** | `POST /disk/mkdir`, `POST /disk/rename`, `POST /batch-rename`, `POST /batch-rename-datetime` |
| **Trash** | `POST /trash/move-to-trash`, `DELETE /delete` |
| **Sync** | `POST /synchronize` |
| **Publish** | `POST /publish/create`, `POST /publish-remote/create` |
| **Health** | `GET /health`, `GET /health/details`, `GET /health/check-for-updates`, `POST /health/version` |
| **Settings** | `GET /env`, `POST /env`, `GET /env/features` |
| **Notifications** | `GET /notification/notification` |
| **Desktop** | `POST /desktop-editor/open` |
| **Cache** | `POST /remove-cache` |

---

## 8. Background Services & Queue

### Queue Backends (configurable per key)

| Backend | Use case |
|---|---|
| `InMemory` | Default; single-instance; lost on restart |
| `Database` | Persistent; survives restarts; suitable for single instance |
| `RabbitMQ` | Multi-instance; full message broker |

### Background Workers

| Service | Trigger | Function |
|---|---|---|
| Sync background | Startup + DiskWatcher events | Incremental disk-to-database sync |
| Thumbnail generation | Import, sync, manual API | Generate missing thumbnails; respects CPU cap |
| Cloud import | Scheduled | Poll configured cloud providers and import new files |
| DiskWatcher | Continuous | File system event listener with debounce |
| Mount watcher | OS daemon | SD card / USB camera detection and auto-import |
| WebSocket heartbeat | Continuous | Keep WebSocket connections alive |

---

## 9. CLI Tools

| Tool | Key flags | Purpose |
|---|---|---|
| `starskyimportercli` | `--path`, `--camera`, `--recursive`, `--origin` | Import files from disk or SD card |
| `starskygeocli` | `--path`, `--gpx` | Apply GPX tracks; reverse geocode a folder |
| `starskywebhtmlcli` | `--path`, `--profile` | Generate HTML publish package |
| `starskywebftpcli` | `--path`, `--profile` | Push publish package to FTP |
| `starskyadmincli` | interactive | Manage user accounts (add, remove, toggle role) |
| `starskysynchronizecli` | `--path` | Manual full sync of filesystem to database |
| `starskythumbnailcli` | `--path` | Pre-generate thumbnails |
| `starskythumbnailmetacli` | — | Sync thumbnail metadata records |
| `starskydemoseedcli` | — | Seed demo data |
| `starskydependenciesdownloadcli` | — | Download ExifTool, FFmpeg, geo data, optimizer |
| `starskymountwatchercli` | `--install`, `--uninstall`, `--status` | Manage mount-watcher OS service |

---

All tools accept `--tenant {id}` (default: the default tenant). `starskywebhtmlcli` with `--tenant` publishes a folder of the storage of the tenant (`--subpath`, or a `--path` inside that storage) to the temp folder of the tenant and never moves the source files.

---

## 10. Configuration Reference

Settings live under the `"app"` JSON key in `appsettings.json`. Override via environment variables using `app__SettingName` (double-underscore).

### Storage & Database

| Key | Default | Description |
|---|---|---|
| `StorageFolder` | _(required)_ | Root of the photo library |
| `DatabaseType` | `sqlite` | `sqlite` or `mysql` (MariaDB) |
| `DatabaseConnection` | `Data Source=app__data.db` | EF Core connection string |
| `ThumbnailTempFolder` | _(auto)_ | Thumbnail output directory |
| `TempFolder` | _(auto)_ | Temporary processing directory |

### External Tools

| Key | Default | Description |
|---|---|---|
| `ExifToolPath` | _(auto-downloaded)_ | Path to ExifTool binary |
| `FfmpegPath` | _(auto-downloaded)_ | Path to FFmpeg binary |
| `ExifToolImportXmpCreate` | `true` | Create XMP sidecar on import |
| `ExiftoolSkipDownloadOnStartup` | `false` | Skip ExifTool auto-download |
| `FfmpegSkipDownloadOnStartup` | `false` | Skip FFmpeg auto-download |
| `GeoFilesSkipDownloadOnStartup` | `false` | Skip offline geo-data download |
| `ImageOptimisationDownloadOnStartup` | `false` | Download MozJPEG optimizer |

### Performance

| Key | Default | Description |
|---|---|---|
| `MaxDegreesOfParallelism` | `6` | Max parallel operations (general) |
| `MaxDegreesOfParallelismThumbnail` | `3` | Max parallel thumbnail operations |
| `CpuUsageMaxPercentage` | `75` | CPU cap for background jobs |
| `ThumbnailGenerationIntervalInMinutes` | `15` | Background generation interval |
| `addMemoryCache` | `true` | Enable in-memory response cache |

### Behaviour

| Key | Default | Description |
|---|---|---|
| `SyncOnStartup` | `true` | Run sync on application start |
| `UseRealtime` | `true` | Enable WebSocket real-time push |
| `UseDiskWatcher` | `true` | Enable filesystem watcher |
| `UseSystemTrash` | _(platform-detected)_ | Use OS trash vs. internal `!delete!` tag |
| `ThumbnailImageFormat` | `webp` | Thumbnail output format |
| `CameraTimeZone` | `Europe/Berlin` | Default camera clock timezone for import |
| `ReadOnlyFolders` | `[]` | Paths that cannot be modified via API |
| `SyncIgnore` | `[".stfolder", "lost+found", …]` | Paths excluded from sync |
| `ImportIgnore` | _(same)_ | Paths excluded from import |

### Authentication

| Key | Default | Description |
|---|---|---|
| `isAccountRegisterOpen` | `false` | Open `/account/register` endpoint |
| `accountRegisterDefaultRole` | `User` | Role assigned to new accounts |
| `accountRegisterFirstRoleAdmin` | `true` | First account becomes Administrator |
| `NoAccountLocalhost` | `false` | Skip auth for localhost (desktop mode) |
| `UseLocalDesktop` | `false` | Enable desktop-specific API behaviour |

### Import Structure

| Key | Default | Description |
|---|---|---|
| `Structure.DefaultPattern` | `/yyyy/MM/yyyy_MM_dd*/yyyyMMdd_HHmmss_{filenamebase}.ext` | Target path pattern for imported files |
| `Structure.Rules` | `[]` | Conditional path overrides by format or origin |
| `ImportTransformation.Rules` | `[]` | Auto-assign ColorClass on import |
| `ImportBackup.Enabled` | `false` | Create backup copy on import |
| `ImportBackup.StorageFolder` | `""` | Backup destination |

### Queue

| Key | Default | Description |
|---|---|---|
| `queue.default` | `InMemory` | Queue backend: `InMemory`, `Database`, `RabbitMq` |
| `queue.rabbitMq.*` | — | RabbitMQ host, port, user, password, vhost |

### Observability

| Key | Default | Description |
|---|---|---|
| `OpenTelemetry.TracesEndpoint` | `null` | OTLP traces endpoint |
| `OpenTelemetry.MetricsEndpoint` | `null` | OTLP metrics endpoint |
| `OpenTelemetry.LoggingEndpoint` | `null` | OTLP logs endpoint |
| `addOpenApi` | `false` | Expose the OpenAPI document (`/openapi/starsky.json`); `addScalar` adds the Scalar UI (formerly Swagger) |
| `EnablePackageTelemetry` | `false` | Opt-in anonymous usage telemetry |
| `CheckForUpdates` | `true` | Check GitHub for new releases on health endpoint |

---

## 11. Desktop Application (WPF — `windows/`)

The WPF desktop app is a native Windows shell around the Starsky web UI.

### Technology Stack

- .NET 10, WPF, `net10.0-windows`, `win-x64`
- `Microsoft.Web.WebView2` for the embedded browser
- `Velopack` for auto-update delivery from GitHub Releases
- `Microsoft.Extensions.Logging` for structured logging

### Services

| Service | Responsibility |
|---|---|
| `BackendService` | Launch/monitor/restart the bundled `starsky.exe` child process |
| `NavigationService` | URL allow-listing; build start URL from settings |
| `SettingsService` | Persist `DesktopSettings` as JSON to `%AppData%\starsky\settings.json` |
| `PortFinder` | Locate a free TCP port for the local backend |
| `RoutePersistenceService` | Save/restore per-window URL routes across sessions |
| `FileWatcherService` | Watch temp folder with debounce (500 ms); skip `.tmp` files |
| `FileDownloadService` | Download photo + XMP sidecar from server; open with default app |
| `RemoteUrlValidator` | Validate a remote server URL by probing `/api/health` |
| `UpdateService` | Check and apply Velopack updates; 4-day suppression window |
| `WebViewEnvironmentService` | Initialise WebView2 user data folder |
| `WindowManager` | Manage multiple `MainWindow` instances; cascade positioning |

### Windows

| Window | Purpose |
|---|---|
| `SplashWindow` | Shown during backend startup; displays status messages |
| `MainWindow` | Browser chrome with menu bar; Ctrl+N (new window), F5 (reload), F12 (DevTools) |
| `SettingsWindow` | Switch Local/Remote mode; set remote URL; toggle update checks |
| `ErrorWindow` | Modal error dialog for startup failures |
| `UpdateWindow` | Update-available prompt with "Update Now" / "Close" |

### Startup Sequence

1. Ensure `%AppData%\starsky\` directories exist
2. Initialise file logging (`%AppData%\starsky\logs\`)
3. Load settings
4. Show splash window
5. **Local mode:** find free port → start `starsky.exe` → poll `/api/health` (60 s timeout) → check version compatibility via `/api/health/version`
6. **Remote mode:** validate `RemoteBaseUrl` is configured
7. Start file watcher; restore saved window states from settings
8. Close splash; open main windows
9. After 5 s: check for Velopack update and show `UpdateWindow` if one is available

### Settings Persisted

```json
{
  "Mode": 0,
  "RemoteBaseUrl": "",
  "UpdateCheckEnabled": true,
  "LastUpdateWarningShown": null,
  "Windows": [
    { "Route": "?f=/", "Left": 100, "Top": 100, "Width": 1200, "Height": 800, "IsMaximized": false }
  ]
}
```

### Data Locations (Windows)

| Purpose | Path |
|---|---|
| Settings | `%AppData%\starsky\settings.json` |
| Logs | `%AppData%\starsky\logs\` |
| WebView2 user data | `%AppData%\starsky\webview2\` |
| Backend database | `%AppData%\starsky\starsky.db` |
| Temp files | `%LocalAppData%\starsky\tempFolder\` |
| Thumbnails | `%AppData%\starsky\thumbnailTempFolder\` |

---

## 12. Test Suite

### Backend Tests (`starsky/starskytest/`)

- Framework: MSTest 4.3.3 on `net10.0` (cross-platform)
- Covers all `starsky.feature.*`, `starsky.foundation.*`, CLI tools, and controllers
- Very large suite; run with `dotnet test starsky/starskytest/starskytest.csproj`

### WPF Desktop Tests (`windows/starsky.Tests/`)

- Framework: xUnit 2.9.2 on `net10.0-windows` (`UseWPF=true`)
- 52 tests across 9 test classes

| Class | Count | Coverage area |
|---|---|---|
| `ApplicationPathsTests` | 5 | Path structure and OS folder mapping |
| `BackendServiceTests` | 5 | Env var injection, exe discovery, lifecycle |
| `DesktopSettingsTests` | 2 | Model defaults and JSON round-trip |
| `FileDownloadServiceTests` | 3 | HTTP download, sidecar failure, write-to-disk |
| `FileWatcherServiceTests` | 6 | Start/stop/dispose lifecycle |
| `NavigationServiceTests` | 6 | URL allow-listing and start URL construction |
| `PortFinderTests` | 3 | Free port discovery |
| `RemoteUrlValidatorTests` | 7 | Scheme validation, HTTP status handling, error cases |
| `RoutePersistenceServiceTests` | 6 | Save/remove/clear/geometry/list-expansion |
| `SettingsServiceTests` | 4 | Load/save/defaults/corrupt-JSON |
| `UpdateServiceTests` | 4 | Disabled check, suppression window, timestamp |

Run with:

```powershell
dotnet test windows/starsky.Tests/starsky.Tests.csproj -c Release --collect:"XPlat Code Coverage"
```

### React Front-end Tests (`starsky/starsky/clientapp/`)

- Jest unit tests + React Testing Library
- Storybook visual component tests
- Cypress end-to-end tests (`end2end-ubuntu-ci.yml`, `end2end-windows-ci.yml`)

---

## 13. CI/CD Pipeline

All pipelines are GitHub Actions (`.github/workflows/`).

| Workflow | Trigger | Purpose |
|---|---|---|
| `webapp-build-net-{ubuntu,windows,macos}.yml` | Push / PR | .NET build and test on three platforms |
| `clientapp-react-linux-ci.yml` | Push / PR | React app tests and lint |
| `clientapp-storybook-netlify.yml` | Push | Publish Storybook to Netlify |
| `desktop-wpf-pr-build-win.yml` | Push to `windows/**` | Build, test, and publish WPF app |
| `desktop-wpf-sonarqube-net.yml` | Push | SonarQube analysis for WPF project |
| `desktop-electron-pr-build-mac-win.yml` | Push / PR | Build Electron app |
| `desktop-release-on-tag-native.yml` | Tag push | Publish desktop release binaries |
| `webapp-docker-release-on-tag-docker-hub.yml` | Tag push | Publish stable Docker image |
| `webapp-unstable-docker-buildx.yml` | `master` push | Push `latest` Docker image to GHCR |
| `end2end-{ubuntu,windows}-ci.yml` | Push / PR | Cypress end-to-end tests |
| `global-codeql-analysis.yml` | Schedule | GitHub CodeQL security scanning |
| `documentation-gh-pages.yml` | Push | Deploy Docusaurus docs to GitHub Pages |
| `global-update-application-version-auto.yml` | Schedule | Auto-bump version number |
| `webapp-sonarqube-clientapp-netcore.yml` | Push | SonarCloud quality gate |

---

## 14. External Dependencies

| Dependency | Purpose | Acquisition |
|---|---|---|
| ExifTool | Read and write IPTC/XMP/EXIF metadata | Auto-downloaded on startup |
| FFmpeg | Video thumbnail extraction and metadata | Auto-downloaded on startup |
| Offline geo dataset | Reverse geocoding (city/state/country) without internet | Auto-downloaded on startup |
| MozJPEG | Image optimisation for publish pipelines | Downloaded if `ImageOptimisationDownloadOnStartup = true` |
| WebView2 Runtime | Embedded browser in WPF desktop app | Pre-installed on Windows 11; otherwise user-installed |
| Velopack | Auto-update delivery for WPF app | Bundled via NuGet |

---

## 15. Intentional Non-Goals

- No mobile native app (the PWA works on mobile browsers)
- No face recognition or AI auto-tagging built-in (metadata editing is manual or via external tools)
- No cloud storage backend (by design; self-hosted only)
- No MySQL 8 support (MariaDB 10.5.12+ only)
- No per-tenant process-wide settings: `/api/env`, the database connection and the tool locations are shared by all tenants
- No tenant-aware desktop apps (the macOS and Windows apps use the default tenant)
