# Thumbnail Cli

## List of [Starsky](../../readme.md) Projects

* [By App documentation](../../starsky/readme.md) _database photo index & import index project_
    * [starsky](../../starsky/starsky/readme.md) _web api application / interface_
        * [clientapp](../../starsky/starsky/clientapp/readme.md) _react front-end application_
    * [starskyImporterCli](../../starsky/starskyimportercli/readme.md)  _import command line
      interface_
    * [starskyMountWatcherCli](../../starsky/starskymountwatchercli/readme.md)  _watch sd cards_
    * [starskyDemoSeedCli](../../starsky/starskydemoseedcli/readme.md) _demo seed data_
    * [starskyDependenciesDownloadCli](../../starsky/starskydependenciesdownloadcli/readme.md) _make
      sure external dependencies are installed_
    * [starskyGeoCli](../../starsky/starskygeocli/readme.md)  _gpx sync and reverse 'geo tagging'_
    * [starskyWebHtmlCli](../../starsky/starskywebhtmlcli/readme.md)  _publish web images to a
      content package_
    * [starskyWebFtpCli](../../starsky/starskywebftpcli/readme.md)  _copy a content package to a ftp
      service_
    * [starskyAdminCli](../../starsky/starskyadmincli/readme.md)  _manage user accounts_
    * [starskySynchronizeCli](../../starsky/starskysynchronizecli/readme.md)  _check if disk changes
      are updated in the database_
    * __[starskyThumbnailCli](../../starsky/starskythumbnailcli/readme.md)  speed web performance by
      generating smaller images__
    * [starskyThumbnailMetaCli](../../starsky/starskythumbnailmetacli/readme.md)  _create small thumbnails from the embedded preview_
    * [Starsky Business Logic](../../starsky/starskybusinesslogic/readme.md) _business logic
      libraries (.NET)_
    * [starskyTest](../../starsky/starskytest/readme.md)  _mstest unit tests (for .NET)_
* [starsky-tools](../../starsky-tools/readme.md) _nodejs tools to add-on tasks_
* [Starsky Desktop](../../readme-desktop.md) _Desktop Application_
    * [Download Desktop App](https://docs.qdraw.nl/download/) _Windows and macOS version_
* [Changelog](../../history.md) _Release notes and history_

## starskyThumbnailCli docs

Generates the thumbnails for the photos in a folder, and can remove thumbnails that are no longer
used. Run it as a cron task to speed up the web interface, or after a bulk import. The web
application also generates missing thumbnails in the background, see
`ThumbnailGenerationIntervalInMinutes` in the
[web application settings](../../starsky/starsky/readme.md#recommend-settings).

```sh
./starskythumbnailcli -p /full/path/to/folder
./starskythumbnailcli -s /2024/05
./starskythumbnailcli -g 1
./starskythumbnailcli -x
```

### Options

| Option | Short | Description |
|---|---|---|
| `--help` | `-h` | Show the help and exit |
| `--thumbnail` | `-t` | Generate thumbnails, takes `true` or `false` _(default `true`)_ |
| `--path` | `-p` | Absolute path on disk. Only folders inside `StorageFolder` are supported. Use `-p` without a value for the current directory |
| `--subpath` | `-s` | Path relative to the storage folder, for example `/2024/05` |
| `--subpathrelative` | `-g` | Select a folder by the number of days ago, `1` is yesterday. Needs a `Structure` that has a date, see [Structure](../../starsky/starsky/readme.md#recommend-settings) |
| `--clean` | `-x` | Remove thumbnails that no longer belong to a file in the database _(default off)_ |
| `--verbose` | `-v` | Show more output |

- Use one of `-p`, `-s` or `-g` to select a folder; subfolders are always included.
- The thumbnails are written to `ThumbnailTempFolder` (`--thumbnailtempfolder` or `-f`).
  The format is set by `ThumbnailImageFormat` (`jpg`, `png` or `webp`, default `webp`).
- With `-x` the cleanup runs after the generation step. To only clean up, add `-t false`.
- The tool also accepts the [shortcut arguments](/docs/getting-started/configuration/config-options)
  such as `--basepath` and `--connection`.

For the thumbnail sources per file type (RAW, HEIC, video) see
[Thumbnail logic](/docs/advanced-options/thumbnail-generation/).
