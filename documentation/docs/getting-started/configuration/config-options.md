---
sidebar_position: 1
description: "Overview of all Starsky configuration options for Docker Compose and the advanced settings, such as the database and storage paths."
title: "Starsky Configuration Options for Docker and Settings"
sidebar_label: "Overview Config Options"
---

# Overview Config Options

Changing values in `docker-compose.yml` or in Advanced Settings always **requires a restart** to
take effect. Open a terminal, run `docker compose stop` and then
`docker compose up -d` to restart all services.

## Web Application

There are a few options that can be changed in the web application.

These options are available though `appsettings.json` and environment variables.

There are no mandatory options, but it's recommended to change the storageFolder
to a folder on your local machine where the picture should be located.

Environment variables are always preferred over `appsettings.json` values.
and should prefix with `app__` and replace `:` with `__` and `.` with `_`.
So `app__databaseType` is the same as `"app":{"databaseType":"mysql"}` in `appsettings.json`.

- [See advanced configuration options for the web application](../../advanced-options/starsky/starsky/readme.md#recommend-settings)

# Command line options

There are separate command line applications that target the specific needs.
See the [Advanced options](../../advanced-options/starsky/readme.md) for more information.

Add the command line argument `--help` option to see all available options.
The options are configured in `appsettings.json` and environment variables and command line
arguments. The shortcut arguments below set the matching `app__*` environment variable:

| Argument | Short | Environment variable |
|---|---|---|
| `--databasetype` | `-d` | `app__DatabaseType` |
| `--connection` | `-c` | `app__DatabaseConnection` |
| `--basepath` | `-b` | `app__StorageFolder` |
| `--thumbnailtempfolder` | `-f` | `app__ThumbnailTempFolder` |
| `--exiftoolpath` | `-e` | `app__ExifToolPath` |
| `--structure` | `-u` | `app__Structure__DefaultPattern` |
| `--subpathrelative` | `-g` | `app__subpathrelative` |
| `--clean` | `-x` | `app__ExifToolImportXmpCreate` |
| `--tempfolder` | `-tf` | `app__TempFolder` |
| `--dependencies` | `-dep` | `app__DependenciesFolder` |
| `--appsettingspath` | `-asp` | `app__appsettingspath` |
| `--appsettingslocalpath` | `-aspl` | `app__appsettingslocalpath` |

Not every command line application supports every argument, run it with `--help` for the exact list.

## Port and listen address

The address Starsky listens on is decided at startup in this order:

1. Kestrel endpoints in `appsettings.json` (`Kestrel:Endpoints`): the settings below are skipped.
2. The `--urls` argument.
3. The `PORT` environment variable: Starsky listens on `http://*:{PORT}` (all interfaces). This
   overrides `ASPNETCORE_URLS`.
4. The `ASPNETCORE_URLS` environment variable.
5. Default: `http://localhost:4000;https://localhost:4001`, reachable from the same machine only.

The Docker image has `EXPOSE 8080` but does not set `PORT`, so in a container you must set `PORT`
(for example `-e PORT=8080`) or `ASPNETCORE_URLS` and publish the same port with `-p`.
Without it the app listens on loopback port 4000 inside the container and is not reachable.

## Manual Overwrite settings for Desktop

If you want to manually overwrite the settings, you can use the `appsettings.local.json` file.
This file is located for macOS `~/Library/Application Support/starsky/appsettings.local.json`
and Windows `C:\Users\<username>\AppData\Local\starsky\appsettings.local.json`.
When using the desktop app the environment variable `app__AppSettingsLocalPath` is used

## Configuration overwrite order

Starsky reads configuration files and environment variables in a fixed order — later items override earlier ones. Use this order when you need to know which value wins when the same key is present in multiple places:

1. `appsettings.json` (project folder)
2. `appsettings.default.json` (project folder)
3. `appsettings.patch.json` (project folder)
4. `appsettings.{machineName}.json` (machine-specific)
5. `appsettings.{machineName}.patch.json` (machine-specific patch)
6. Environment variable: `app__appsettingspath` (path to an `appsettings.json` to load)
7. Environment variable: `app__appsettingslocalpath` (path to an `appsettings.local.json` to load)
8. Specific environment variables (for example `app__storageFolder`, `app__databaseConnection`, etc.)

Notes:
- Environment variables use the `app__` prefix and replace `:` with `__` and `.` with `_` (for example `app__databaseType`).
- Environment variables and the `app__appsettings*` paths are a convenient way to override settings without editing files.

### Storage Folder Mappings (example)

`StorageFolderMappings` lets you point a virtual sub-path to a physical directory outside
`StorageFolder` — useful for mounting cold-storage or archive drives without moving files.

Environment variable example (one variable per mapping):

```
app__StorageFolderMappings__/archive/2020=/data/cold-storage/2020
```

Or `appsettings.json` section:

```json
"StorageFolderMappings": {
  "/archive/2020": "/data/cold-storage/2020",
  "/archive/2021": "/data/cold-storage/2021"
}
```

The physical directory must exist before the application starts. After adding a mapping, run a
recursive sync so the virtual folder is indexed.


### Import Backup (example)

The Import Backup feature can be configured either via environment variables or in `appsettings.json`. This is an example, it can be used with all features in the appSettings

Environment variable example:

```json
"app__ImportBackup__Enabled": "true",
"app__ImportBackup__StorageFolder": "/data/backup_camera/1/"
```

Or `appsettings.json` section:

```json
"ImportBackup": {
	"Enabled": "false",
	"StorageFolder": ""
}
```

When enabled, imported files are copied to the configured storage folder using a fixed filename structure (for example `20260326_082007_Schermafbeelding-2026-03-26-om-082007.png`).

For more details see the Import documentation: [Import Backup](../../features/import/import.md#import-backup)

## Settings by topic

Every setting is described, with its default, in the
[web application settings](../../advanced-options/starsky/starsky/readme.md#recommend-settings).
Use this table to find the names that belong together. Names are not case-sensitive.

| Topic | Settings |
|---|---|
| Storage and folders | `StorageFolder`, `StorageFolderMappings`, `ReadOnlyFolders`, `ThumbnailTempFolder`, `TempFolder`, `DependenciesFolder`, `Structure` |
| Database | `DatabaseType`, `DatabaseConnection` |
| Accounts and security | `IsAccountRegisterOpen`, `AccountRegisterDefaultRole`, `AccountRegisterFirstRoleAdmin`, `AccountRolesByEmailRegisterOverwrite`, `NoAccountLocalhost`, `UseRateLimiting`, `DataProtectionCertificatePath`, `DataProtectionCertificatePassword` |
| HTTPS and proxies | `UseHttpsRedirection`, `HttpsOn`, `TrustedProxies`, `TrustedProxiesCloudflare`, [port and listen address](#port-and-listen-address) |
| Synchronization | `UseDiskWatcher`, `UseDiskWatcherIntervalInMilliseconds`, `SyncOnStartup`, `SyncIgnore`, `SyncAlwaysUpdateLastEditedTime` |
| Import | `ImportIgnore`, `ImportBackup`, `ImportTransformation`, `ImportMountWatcher`, `MetaThumbnailOnImport`, `ExifToolImportXmpCreate`, `CloudImport` |
| Thumbnails | `ThumbnailImageFormat`, `ThumbnailGenerationIntervalInMinutes`, `ThumbnailCleanupSkipOnStartup`, `RawDecodeThumbnail`, `NativePreviewThumbnail`, `EmbeddedRawThumbnail`, `HeifDecodeThumbnail`, `GpxThumbnailOpenStreetMap` |
| Performance | `MaxDegreesOfParallelism`, `MaxDegreesOfParallelismThumbnail`, `CpuUsageMaxPercentage`, `AddMemoryCache`, `Queue` |
| External tools | `ExifToolPath`, `FfmpegPath`, `ExiftoolSkipDownloadOnStartup`, `FfmpegSkipDownloadOnStartup`, `FfmpegSkipPreflightCheck`, `GeoFilesSkipDownloadOnStartup`, `ImageOptimisationDownloadOnStartup` |
| Dates and time | `CameraTimeZone`, `VideoUseLocalTime` |
| Publishing | `PublishProfiles`, `PublishProfilesDefaults`, `PublishProfilesRemote` |
| Desktop app | `UseLocalDesktop`, `DefaultDesktopEditor`, `DesktopCollectionsOpen`, `DesktopEditorAmountBeforeConfirmation`, `UseSystemTrash`, `AppSettingsPath`, `AppSettingsLocalPath` |
| Realtime and updates | `UseRealtime`, `CheckForUpdates`, see [Health and updates](../../features/health-and-updates.md) |
| API and AI agents | `AddOpenApi`, `AddScalar`, `AddOpenApiExport`, `AddOpenApiExportExitAfter`, `McpEnabled`, `McpAllowWrite`, `McpMaxItemsPerCall` |
| Logging and telemetry | `Verbose`, `OpenTelemetry`, `EnablePackageTelemetry`, `EnablePackageTelemetryDebug`, `EnableCrashReports`, `Sentry` |
| Demo environments | `DemoData`, `DemoUnsafeDeleteStorageFolder` |

### Settings you cannot set

Two properties of the settings object are not configuration options:

- `ApplicationType`: set by each application on startup, to tell the web application from the
  command line tools (for example `Thumbnail` or `DemoSeed`). Do not set it in a settings file or
  environment variable, the application overwrites it.
- `CameraTimeZoneInfo`: a derived value that is built from `CameraTimeZone`. Set `CameraTimeZone`
  (for example `Europe/Amsterdam`) instead.

## Other settings

- `CloudImport`: see [Cloud import](../cloud-import/readme.md) for the provider settings.
- `McpEnabled`, `McpAllowWrite` and `McpMaxItemsPerCall`: see [MCP for AI agents](../../features/mcp.md).
- `ReadOnlyFolders`: list of folders that can never be edited, for example
  `app__ReadOnlyFolders__0=/archive`. The default is an empty list.
- `TrustedProxies` and `TrustedProxiesCloudflare`: see [Proxies](../proxies/nginx.md).
- All other settings are listed in the [web application settings](../../advanced-options/starsky/starsky/readme.md#recommend-settings).
