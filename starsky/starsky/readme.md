# Web API application

## List of [Starsky](../../readme.md) Projects

* [By App documentation](../../starsky/readme.md) _database photo index & import index project_
    * __[starsky](../../starsky/starsky/readme.md) web api application / interface__
        * [clientapp](../../starsky/starsky/clientapp/readme.md) _react front-end application_
    * [starskyImporterCli](../../starsky/starskyimportercli/readme.md)  _import command line
      interface_
    * [starskyMountWatcherCli](../../starsky/starskymountwatchercli/readme.md)  _watch sd cards_
    * [starskyDemoSeedCli](../../starsky/starskydemoseedcli/readme.md)  _demo seed data_
    * [starskyDependenciesDownloadCli](../../starsky/starskydependenciesdownloadcli/readme.md)
      _make sure external dependencies are installed_
    * [starskyGeoCli](../../starsky/starskygeocli/readme.md)  _gpx sync and reverse 'geo tagging'_
    * [starskyWebHtmlCli](../../starsky/starskywebhtmlcli/readme.md)  _publish web images to a
      content package_
    * [starskyWebFtpCli](../../starsky/starskywebftpcli/readme.md)  _copy a content package to a ftp
      service_
    * [starskyAdminCli](../../starsky/starskyadmincli/readme.md)  _manage user accounts_
    * [starskySynchronizeCli](../../starsky/starskysynchronizecli/readme.md)  _check if disk changes
      are updated in the database_
    * [starskyThumbnailCli](../../starsky/starskythumbnailcli/readme.md)  _speed web performance by
      generating smaller images_
    * [starskyThumbnailMetaCli](../../starsky/starskythumbnailmetacli/readme.md)  _create small thumbnails from the embedded preview_
    * [Starsky Business Logic](../../starsky/starskybusinesslogic/readme.md) _business logic
      libraries (.NET)_
    * [starskyTest](../../starsky/starskytest/readme.md)  _mstest unit tests (for .NET)_
* [starsky-tools](../../starsky-tools/readme.md) _nodejs tools to add-on tasks_
* [Starsky Desktop](../../readme-desktop.md) _Desktop Application_
    * [Download Desktop App](https://docs.qdraw.nl/download/) _Windows and macOS version_
* [Changelog](../../history.md) _Release notes and history_

## starsky/starsky docs

### Structure configuration:

When setup Starksy there are two options to configure the installation.
There is a list of required settings. First the `appsettings.json` is loaded and the environment
variables are overwriting features.
The command line arguments are shortcuts to set an in-app environment variable.

### The order of reading settings

You could use machine specific configuration files: appsettings.machinename.json _(and replace
machinename with your computer name in lowercase)_

1. You can use `appsettings.json` inside the application folder to set base settings.
   The files are read in this order, a value in a later file overwrites an earlier one
   (files that do not exist are skipped):
    - `appsettings.json`
    - `appsettings.default.json`
    - `appsettings.patch.json`
    - `appsettings.computername.json`
    - `appsettings.computername.patch.json`
    - the file set by `app__appsettingspath` (settings saved by the user in the app)
    - the file set by `app__appsettingslocalpath` (manual settings)

2. Use Environment variables to overwrite those base settings
   For `ThumbnailTempFolder` use `app__ThumbnailTempFolder`
   ([source](https://github.com/aspnet/Configuration/commit/cafd2e53eb71a6d0cecc60a9e38ea1df2dafb916))  
   Dictionaries can be used this way: `app__accountRolesByEmailRegisterOverwrite__test@mail.be`
3. Command line arguments. The Cli applications accept shortcuts such as `--basepath`,
   `--thumbnailtempfolder`, `--tempfolder`, `--dependencies`, `--appsettingspath` and
   `--appsettingslocalpath` that set the matching `app__*` environment variable. Run a Cli
   application with `--help` to see the options it supports

### Required settings to start

1. To start it is __not__ mandatory to adjust any settings. However it is recommended to change the
   `StorageFolder` to a folder on your local machine where the picture should be located.

### Recommend settings {#recommend-settings}

The defaults below are those of a development build (`./bin/Debug/net10.0/`). In the Docker image
and the desktop app other locations are used, see the matching getting-started page.

1. `ThumbnailTempFolder` - For storing thumbnails (
   default: `./bin/Debug/net10.0/thumbnailTempFolder`)
2. `StorageFolder` - For the main photo directory (default: `./bin/Debug/net10.0/storageFolder`)
3. `DatabaseType` - `mysql`, `sqlite` or  `inmemorydatabase` are supported (default: `sqlite`)
4. `DatabaseConnection` - The connection-string to the database (
   default: `./bin/Debug/net10.0/data.db`)
5. `CameraTimeZone` - The timezone of the Camera, for example `Europe/Amsterdam` (defaults to your
   local timezone)

### Optional settings

1. `Structure` - The structure that will be used when you import files, _has a default fallback_.
2. `DependenciesFolder` - where store the data of external dependencies used _default folder in
   project_
3. `ReadOnlyFolders` - Accepts a list of folders that never may be edited, _defaults a empty list_
4. `AddMemoryCache` - Enable caching _(default true)_
5. `AddOpenApi` - To expose the OpenAPI document of all REST-services at `/openapi/starsky.json` _(default false)_. Use `AddScalar` to show the Scalar user interface at `/scalar`, this also enables `AddOpenApi` _(default false)_
6. `ExifToolImportXmpCreate` - is used to create at import time a xmp file based on the raw image _(
   default true)_
7. `AddOpenApiExport` - To Export the OpenAPI definitions on startup _(default false)_
   `McpEnabled`, `McpAllowWrite` and `McpMaxItemsPerCall` configure the MCP endpoint for AI agents,
   see [MCP for AI agents](/docs/features/mcp)
8. `Verbose` - show more console logging  _(default false)_
9. `PublishProfiles` - settings to configure publish output, used by starskyWebHtmlCli and publish
    button. The ftp targets used by starskyWebFtpCli are configured with `PublishProfilesRemote`
12. `ExifToolPath` - A path to Exiftool.exe _to ignore the included ExifTool_
13. `isAccountRegisterOpen` - Allow everyone to register an account _(default false)_
14. `AccountRegisterDefaultRole` When a user is new and register an account, give it the role User
    or Administrator _(default User)_
15. `useHttpsRedirection` - Redirect users to https page. You should enable before going to
    production.
    This toggle is always disabled in debug/develop mode _(default false)_
16. `httpsOn` Set all cookies in https Mode. You should enable before going to production. _(default
    false)_
17. `Name` Name of the application, does not have much effect _(default Starsky)_
18. `AppSettingsPath` To store the settings by user (can overwritten by app when clicking in
    settings) in the AppData folder _(default empty string)_
19. `appsettingsLocalPath` To store manual settings in the AppData folder _(default empty string)_
20. `UseRealtime` Update the user interface realtime _default true_
21. `UseDiskWatcher` Watch the disk for changes and update the database _default true_
22. `CheckForUpdates` Check if there are updates on github and notify the user _default true_
23. `SyncIgnore` Ignore pattern to not include disk items while running sync, uses always unix style
    and startsWith _default list with: /lost+found, /.stfolder, /.git_
24. `ImportIgnore` ImportIgnore filter  _default list with: "lost+found" ".Trashes"_
25. `MaxDegreesOfParallelism` Number of jobs running in background _default 6_
26. `MetaThumbnailOnImport` Create small thumbnails after import, is very fast _default true_
27. `EnablePackageTelemetry` Telemetry is send for service improvement _default true_
28. `EnablePackageTelemetryDebug` Debug Telemetry _default false_
29. `AddOpenApiExportExitAfter` Quit application after exporting the OpenAPI file, should
    have `AddOpenApi` and `AddOpenApiExport` enabled _default false_
30. `NoAccountLocalhost` No login needed when on localhost, used in Desktop App
31. `VideoUseLocalTime` Use localtime by Camera make and model instead of UTC
32. `SyncOnStartup` Sync Database on changes since latest start _default true_
33. `ThumbnailGenerationIntervalInMinutes` Interval to generate thumbnails, to disable use value
    lower than 3 _default 15_
34. `GeoFilesSkipDownloadOnStartup` Skip download of GeoFiles on startup, _recommend to keep this
    false or null_ - _default false_
35. `ExiftoolSkipDownloadOnStartup` Skip download of Exiftool on startup, _recommend to keep this
    false or null_ - _default false_
36. `AccountRolesByEmailRegisterOverwrite` Overwrite the default role for a user by email address,
    _default empty list_
37. `OpenTelemetry` See logging in an external service, _default no enabled_
    see [OpenTelemetry](https://docs.qdraw.nl/docs/developer-guide/logging/opentelemetry/)
38. `UseLocalDesktop` Enable local desktop features (hide trash in Ui / Open in Application)
    _default false_ _in app true_
39. `DefaultDesktopEditor` List of Properties that contain the default editor by imageFormat
    _default none_
40. `ThumbnailCleanupSkipOnStartup` Skip the cleanup of the thumbnail folder on startup
    _default false_
41. `CpuUsageMaxPercentage` - Maximum CPU usage percentage for background tasks (default 75).
42. `FfmpegSkipDownloadOnStartup` - Skip downloading FFmpeg on startup (default false).
43. `FfmpegSkipPreflightCheck` - Skip preflight checks for FFmpeg (default false).
44. `FfmpegPath` - Path to the FFmpeg executable.
45. `SyncAlwaysUpdateLastEditedTime` - Update the last edited time in the database during sync (
    default true).
46. `UseSystemTrash` - Use the system trash for file deletions if supported (default null).
47. `Queue` - Configure background queues per queue name. Use `InMemory`, `Database` or `RabbitMq`.
    Existing queues stay `InMemory` by default. `Queue.Default` is the fallback,
    `Queue.Queues` contains per-queue overrides, and `Queue.RabbitMq` stores shared broker settings.
48. `DataProtectionCertificatePath` - Optional path to a PKCS#12 (`.pfx`) certificate. When set, new
    data protection keys (these sign the login cookie) are encrypted with it before they are stored in
    the database, so reading the database alone is not enough to forge a login cookie. Existing keys
    stay readable and are replaced by encrypted ones when the key rotates (every 90 days). The app
    does not start when the file is missing or the password is wrong. This setting is never written
    to the settings file by the settings API, set it with the environment variable
    `app__DataProtectionCertificatePath` _(default empty, keys are stored unencrypted)_
49. `DataProtectionCertificatePassword` - Password for the certificate above, can be empty. Use
    the environment variable `app__DataProtectionCertificatePassword`
50. `UseRateLimiting` - Limit the requests per client IP on the endpoints that work without a login
    (login, register, health check for updates, geo lookup, search suggest). Turn off when a
    reverse proxy already does this. Use the environment variable `app__UseRateLimiting`
    _(default true)_
51. `TrustedProxies` - List of IP addresses or CIDR ranges of reverse proxies whose
    `X-Forwarded-For`/`X-Forwarded-Proto` headers are trusted, for example
    `app__TrustedProxies__0=172.17.0.1`. When this list (or `TrustedProxiesCloudflare`) is not empty,
    only these addresses are trusted and the default trust of loopback (`127.0.0.1`/`::1`) is
    dropped, add them yourself when the proxy runs on the same host. Hostnames are not supported and
    invalid entries are ignored. See [nginx](/docs/getting-started/proxies/nginx) and
    [Cloudflare](/docs/getting-started/proxies/cloudflare) _(default empty, only loopback is
    trusted)_
52. `TrustedProxiesCloudflare` - Trust the published Cloudflare IP ranges, use this when Cloudflare is
    your reverse proxy. Can be combined with `TrustedProxies` _(default false)_
53. `StorageFolderMappings` - Map a sub folder of the storage folder to another location on disk,
    see [Storage Folder Mappings](/docs/getting-started/configuration/config-options#storage-folder-mappings-example)
54. `AccountRegisterFirstRoleAdmin` - The first account that is created becomes an administrator, other
    accounts get `AccountRegisterDefaultRole` _(default true)_
55. `MaxDegreesOfParallelismThumbnail` - Number of thumbnail jobs running in the background at the same
    time _(default 3)_
56. `ThumbnailImageFormat` - Image format of the generated thumbnails: `jpg`, `png` or `webp`
    _(default webp)_
57. `UseDiskWatcherIntervalInMilliseconds` - Time to wait before the same disk watcher request is
    accepted again, to avoid duplicate requests _(default 10000)_
58. `ImageOptimisationDownloadOnStartup` - Download the image optimisation tools on startup,
    _recommend to keep this false_ _(default false)_
59. `EnableCrashReports` - Send anonymous crash reports (unhandled exceptions only, no personal data).
    Only active when a DSN is available. Disable with `app__EnableCrashReports=false` _(default true)_
60. `CloudImport` - Automatic import from cloud storage, see
    [Cloud import](/docs/getting-started/cloud-import/)
61. `MailImport` - Automatic import of attachments from IMAP mailboxes (cron or interval), see
    [Mail import](/docs/getting-started/mail-import/)
62. `DesktopCollectionsOpen` - Which files are opened when a collection is opened in the desktop
    editor, see [Open in desktop editor](/docs/getting-started/configuration/desktop-open)
63. `DesktopEditorAmountBeforeConfirmation` - Number of files that can be opened in the desktop editor
    before the user needs to confirm _(default not set)_
64. `TempFolder` - Location of the temp folder, for example used while importing and exporting. The
    CLI option is `--tempfolder` _(default folder in the application folder)_
65. `PublishProfilesDefaults` and `PublishProfilesRemote` - Default values for publish profiles and
    the remote (ftp) targets, see [Publish remote](/docs/features/publish-remote)
66. `DemoUnsafeDeleteStorageFolder` and `DemoData` - Only for demo environments. When
    `DemoUnsafeDeleteStorageFolder` is enabled **the storage folder is deleted on every startup**, use
    it only together with a throwaway `app__storageFolder` _(default false)_. `DemoData` contains the
    data used to seed the demo
    `DemoTenantIds` lists other tenants that are reset and seeded too, a tenant that is not listed is
    never deleted _(default empty: only the default tenant)_
67. `McpEnabled` _(default false)_, `McpAllowWrite` _(default false)_ and `McpMaxItemsPerCall`
    _(default 25)_ - see [MCP for AI agents](/docs/features/mcp)
68. `RawDecodeThumbnail` - Make thumbnails of RAW files by decoding the sensor data (managed code,
    no embedded preview). Slower; unsupported formats fall back to the embedded preview
    _(default true)_
69. `NativePreviewThumbnail` - Use the operating system preview (macOS) as a source for thumbnails;
    set to false to skip it _(default true)_
70. `EmbeddedRawThumbnail` - Use the preview embedded in RAW files as a source for thumbnails;
    set to false to skip it _(default true)_
71. `HeifDecodeThumbnail` - Make thumbnails of HEIC files with the built-in managed decoder when the
    operating system preview fails (e.g. Linux and Docker). Slower than a native decoder; HEIC
    files with inter-coded frames, overlays or more than 10 bits fall back to no thumbnail
    _(default true)_
72. `GpxThumbnailOpenStreetMap` - Use OpenStreetMap tiles as background of GPX thumbnails (landscape 3:2
    image, one line per track segment). The tile coordinates, so the rough location of the
    track, are sent to tile.openstreetmap.org. When that server is not reachable the background
    is white; set to false to never make a request _(default true)_

#### Properties that are not settings

- `ApplicationType` is set by each application on startup (web, or a Cli tool such as `Thumbnail`
  or `DemoSeed`). Do not set it, it is overwritten.
- `CameraTimeZoneInfo` is derived from `CameraTimeZone`. Set `CameraTimeZone` instead.

For the settings grouped by topic, see [Config options](/docs/getting-started/configuration/config-options#settings-by-topic).

### Appsettings.json example

```json
{
  "App": {
    "ThumbnailTempFolder": "Y:\\data\\photodirectory\\temp",
    "StorageFolder": "Y:\\data\\photodirectory\\storage",
    "DatabaseType": "mysql",
    "DatabaseConnection": "Server=mysqlserver.nl;database=dbname;uid=username;pwd=password;",
    "Queue": {
      "Default": "InMemory",
      "DatabasePollIntervalInMilliseconds": 500,
      "Queues": {
        "ImageClassification": "Database",
        "Update": "InMemory",
        "Thumbnail": "InMemory",
        "DiskWatcher": "InMemory"
      },
      "RabbitMq": {
        "Host": "localhost",
        "Port": 5672,
        "Username": "guest",
        "Password": "guest",
        "VirtualHost": "/"
      }
    },
    "Structure": {
        "DefaultPattern": "/yyyy/MM/yyyy_MM_dd*/yyyyMMdd_HHmmss_{filenamebase}.ext"
    },
    "ReadOnlyFolders": ["/2015","/2018"],
    "AddMemoryCache": "true",
    "CameraTimeZone": "America/New_York",
    "ImportIgnore": ["lost+found"]
  }
}
```

> Note: When using a boolean in the json add quotes. Booleans without quotes are ignored

> Tip: When using the `mysql`-setting, make sure the database uses `utf8mb4` and as
> collate `utf8mb4_unicode_ci` to avoid encoding errors.

### Queue backend configuration

Starsky background queues can now be configured per queue. The queue name is the same key that is
used in settings, database persistence and RabbitMQ queue naming.

Current queue keys are:

- `Update`
- `Thumbnail`
- `DiskWatcher`
- `ImageClassification`

Available backends:

- `InMemory` - current/default behavior, fastest and simplest for a single process
- `Database` - queue items are stored in the Starsky database and picked up by listeners
- `RabbitMq` - queue items are sent to RabbitMQ using the shared broker settings in `Queue.RabbitMq`

#### Typical example

Use database-backed image classification while keeping existing queues in memory:

```json
{
  "App": {
    "Queue": {
      "Default": "InMemory",
      "Queues": {
        "ImageClassification": "Database"
      }
    }
  }
}
```

#### RabbitMQ example

Switch one queue to RabbitMQ and keep the rest on the default backend:

```json
{
  "App": {
    "Queue": {
      "Default": "InMemory",
      "Queues": {
        "ImageClassification": "RabbitMq"
      },
      "RabbitMq": {
        "Host": "rabbitmq",
        "Port": 5672,
        "Username": "guest",
        "Password": "guest",
        "VirtualHost": "/"
      }
    }
  }
}
```

#### Environment variable examples

For container or CI environments, the same settings can be provided by environment variables:

- `app__queue__default=InMemory`
- `app__queue__queues__imageclassification=Database`
- `app__queue__rabbitmq__host=rabbitmq`
- `app__queue__rabbitmq__port=5672`

#### Merge behavior

Queue settings participate in normal appsettings merge behavior. This means you can keep defaults in
`appsettings.default.json`, override them in `appsettings.patch.json`, and override them again with
machine-specific or environment-based settings.

## Structure configuration change in version 0.7.0

In versions older than 0.7.0 the `Structure` was set to: This changed is changed in version 0.7.0

```
{
    "Structure": "/yyyy/MM/yyyy_MM_dd*/yyyyMMdd_HHmmss_{filenamebase}.ext" // legacy
}
```

#### Appsettings Notes

1. Structure uses slash as directory separators for Linux and Windows
2. The settings: `ExifToolPath`, `ThumbnailTempFolder` and  `StorageFolder` uses the system path
   directory separators
3. When using Windows please double escape (`\\`) system path's

### Warmup script

The default behavior of .NET is to load everything first.
To be sure that the application is warm before someone arrives, please
check `tools/starsky-warmup.sh`.

### Search Docs

Advanced queries are supported by the basic search engine.

__All text (not number or date) driven search queries use a contain search__

#### Search operators documentation

| Search options        | example                              | description                   |
|-----------------------|--------------------------------------|-------------------------------|
| __-tags__             | test                                 | default option                |
| -tags                 | -tags="testtag"                      |                               |
| -tags                 | -test apple                          | Ignore the keyword test       |
| -tags                 | -Tags-"test"                         | Ignore the keyword test       |
| -tags                 | apple banana                         | search for apple or banana    |
| __-title__            | -title="example"                     |                               |
| __-filepath__         | -filepath="/path"                    | -inurl is the same            |
| __-filename__         | -filename="file.jpg"                 |                               |
| __-filehash__         | -filehash=3DB75N7JJ6FDOPZY4YHGX4TL   |                               |
| __-parentdirectory__  | -parentdirectory="/2019"             |                               |
| __-description__      | -description="search"                |                               |
| __-imageformat__      | -ImageFormat="jpg"                   | include `jpeg`                |
| -imageformat          | -ImageFormat="tiff"                  | including `dng`               |
| -imageformat          | -ImageFormat="bmp"                   |                               |
| -imageformat          | -ImageFormat="gif"                   |                               |
| -imageformat          | -ImageFormat="png"                   |                               |
| -imageformat          | -ImageFormat="xmp"                   |                               |
| -imageformat          | -ImageFormat="gpx"                   |                               |
| __-datetime__         | -datetime=1                          | search for yesterday          |
| -datetime             | -datetime\>12 -datetime\<2           | between 2 and 12 days ago     |
| -datetime             | -datetime=2020-01-01                 | between 00:00:00 and 23:59:59 |
| -datetime             | -datetime=2020-01-01T14:35:29        | on this exact time            |
| __-addtodatabase__    | -addtodatabase=1                     | search for yesterday          |
| -addtodatabase        | -addtodatabase\>12 -addtodatabase\<2 | between 2 and 12 days ago     |
| -addtodatabase        | -addtodatabase=2020-01-01            | between 00:00:00 and 23:59:59 |
| -addtodatabase        | -addtodatabase=2020-01-01T14:35:29   | on this exact time            |
| __-lastedited__       | -lastedited=1                        | search for yesterday          |
| -lastedited           | -lastedited\>12 -lastedited\<2       | between 2 and 12 days ago     |
| -lastedited           | -lastedited=2020-01-01               | between 00:00:00 and 23:59:59 |
| -lastedited           | -lastedited=2020-01-01T14:35:29      | on this exact time            |
| __-isdirectory__      | -isdirectory=true                    | search for folders            |
| -isdirectory          | -isdirectory=false                   | search for items              |
| __-make__             | -make=Apple                          | brand name of the camera      |
| __-model__            | -model="iPhone SE"                   | search for camera model       |
| __-lensmodel__        | -lensmodel="LensName"                | search for lens model         |
| __-makecameraserial__ | -makecameraserial="0192"             | search for camera body serial |
| __-colorclass__       | -colorclass=1                        | search for colorClass         |
| -colorclass           | -colorclass=0                        | No Color / None               |
| -colorclass           | -colorclass=1                        | Purple / Winner               |
| -colorclass           | -colorclass=2                        | Red / WinnerAlt               |
| -colorclass           | -colorclass=3                        | Orange / Superior             |
| -colorclass           | -colorclass=4                        | Yellow / SuperiorAlt          |
| -colorclass           | -colorclass=5                        | Green / Typical               |
| -colorclass           | -colorclass=6                        | Azure / TypicalAlt            |
| -colorclass           | -colorclass=7                        | Blue / Extras                 |
| -colorclass           | -colorclass=8                        | Grey / No name                |
| __software__          | -software:"photoshop"                | Last edited this app          |
| __artist__            | -artist:"your-name"                  | Some cameras store an artist  |

### Rest API documentation

Starsky has a Json restful API. There is a Scalar API reference available at `/scalar`
and in the documentation there is a API chapter

> Tip: Breaking changes are documented in `./history.md`

### OpenAPI / Scalar

There is an OpenAPI definition, shown with [Scalar](https://scalar.com/).
You could enable this by setting the following values:

By default this feature is disabled, please use the `AddOpenApi` and `AddScalar` definitions in
the AppSettings or use the following environment variables:

```
app__AddOpenApi=true
app__AddScalar=true
```

This is the default location of the Scalar API reference and the OpenAPI document

```
http://localhost:4000/scalar
http://localhost:4000/openapi/starsky.json
```

### Known 'There are critical errors in the following components:'

When the UI starts there is an Health API check to make sure that some important components works
good

#### Disk Space errors

- __Storage_StorageFolder__ There is not enough disk space available on the storage folder location
- __Storage_ThumbnailTempFolder__ There is not enough disk space available on the thumbnails folder
  location
- __Storage_TempFolder__ There is not enough disk space available on the temp folder location

#### Folder or file not exist errors

- __Exist_StorageFolder__ The Storage Folder does not exist, please create it first.
- __Exist_TempFolder__ The Temp Folder does not exist, please create it first.
- __Exist_ExifToolPath__ ExifTool is not linked, you need this to write meta data to files.ExifTool.
  Try to remove the _temp folder_ and run the Application again.
- __Exist_ThumbnailTempFolder__ The Thumbnail cache Folder does not exist, please create it first.

#### Date issues

- __DateAssemblyHealthCheck__  this setting checks if your current datetime is newer than when this
  application is build

#### ApplicationDbContext, Mysql or Sqlite

There is also a check to make sure the database runs good

#### Open Telemetry

Health issues are also reported to Open Telemetry This only is when a valid key is configured.

### Known issues

#### DiskWatcher in combination with child folders that have no access

When using `useDiskwatcher: true` and there are child folders that are not allowed to read
For example the `lost+found` folder

```
drwx------ 2 root root  16K Apr 16  2018 lost+found
```

Then DiskWatcher is stopping and retry 20 times before the state will be disabled

```
[DiskWatcher] (catch-ed) Access to the path '/mnt/external_disk/lost+found' is denied
```

Solution: make sure that all child folder are accessible

#### DiskWatcher in combination with macOS APFS Disk

When you set `/System/Volumes/Data` to watch for changes this makes the application crash with
`System.ArgumentOutOfRangeException` when a single file is changed. There is currently no solution
for this problem other than don't use the Diskwatcher with this location.

```c#
Unhandled exception. System.ArgumentOutOfRangeException: Specified argument was out of the range of valid values.
   at System.IO.FileSystemWatcher.RunningInstance.ProcessEvents(Int32 numEvents, Byte** eventPaths, FSEventStreamEventFlags* eventFlags, UInt64* eventIds, FileSystemWatcher watcher)
   at System.IO.FileSystemWatcher.RunningInstance.<>c__DisplayClass14_0.<FileSystemEventCallback>b__0(Object o)
   at System.Threading.ExecutionContext.RunInternal(ExecutionContext executionContext, ContextCallback callback, Object state)
--- End of stack trace from previous location where exception was thrown ---
   at System.Threading.ExecutionContext.RunInternal(ExecutionContext executionContext, ContextCallback callback, Object state)
   at System.Threading.ExecutionContext.Run(ExecutionContext executionContext, ContextCallback callback, Object state)
   at System.IO.FileSystemWatcher.RunningInstance.FileSystemEventCallback(IntPtr streamRef, IntPtr clientCallBackInfo, IntPtr numEvents, Byte** eventPaths, FSEventStreamEventFlags* eventFlags, UInt64* eventIds)
...
```
