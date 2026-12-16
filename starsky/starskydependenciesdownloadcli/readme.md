# Dependencies Download Cli

## List of [Starsky](../../readme.md) Projects

* [By App documentation](../../starsky/readme.md) _database photo index & import index project_
    * [starsky](../../starsky/starsky/readme.md) _web api application / interface_
        * [clientapp](../../starsky/starsky/clientapp/readme.md) _react front-end application_
    * [starskyImporterCli](../../starsky/starskyimportercli/readme.md)  _import command line
      interface_
    * [starskyMountWatcherCli](../../starsky/starskymountwatchercli/readme.md)  _watch sd cards_
    * [starskyDemoSeedCli](../../starsky/starskydemoseedcli/readme.md) _demo seed data_
    * __[starskyDependenciesDownloadCli](../../starsky/starskydependenciesdownloadcli/readme.md)
      make sure external dependencies are installed__
    * [starskyGeoCli](../../starsky/starskygeocli/readme.md)  _gpx sync and reverse 'geo tagging'_
    * [starskyWebHtmlCli](../../starsky/starskywebhtmlcli/readme.md)  _publish web images to a
      content package_
    * [starskyWebFtpCli](../../starsky/starskywebftpcli/readme.md)  _copy a content package to a ftp
      service_
    * [starskyAdminCli](../../starsky/starskyadmincli/readme.md)  manage user accounts
    * [starskySynchronizeCli](../../starsky/starskysynchronizecli/readme.md)  _check if disk changes
      are updated in the database_
    * [starskyThumbnailCli](../../starsky/starskythumbnailcli/readme.md)  _speed web performance by
      generating smaller images_
    * [starskyThumbnailMetaCli](../../starsky/starskythumbnailmetacli/readme.md)  _create small
      thumbnails from the embedded preview_
    * [Starsky Business Logic](../../starsky/starskybusinesslogic/readme.md) _business logic
      libraries (.NET)_
    * [starskyTest](../../starsky/starskytest/readme.md)  _mstest unit tests (for .NET)_
* [starsky-tools](../../starsky-tools/readme.md) _nodejs tools to add-on tasks_
* [Starsky Desktop](../../readme-desktop.md) _Desktop Application_
    * [Download Desktop App](https://docs.qdraw.nl/download/) _Windows and macOS version_
* [Changelog](../../history.md) _Release notes and history_

## starskyDependenciesDownloadCli docs

Downloads the external tools that Starsky needs: the geo data files, ExifTool, FFmpeg and the image
optimisation tools. The tools are stored in the `DependenciesFolder`
(`--dependencies` or `app__DependenciesFolder`). This is for example used when building a package
for another operating system.

Use `--runtime` to select the target platforms, separated by a comma:

```sh
./starskydependenciesdownloadcli --runtime linux-x64,osx-arm64
```

### What is downloaded

| Tool | Used for |
|---|---|
| Geo data files | Offline reverse geocoding (city and country names) |
| ExifTool | Reading and writing metadata |
| FFmpeg | Video thumbnails and video metadata |
| Image optimisation tools (MozJpeg) | Smaller output for [web publishing](/docs/features/webhtmlpublish) |

- The runtime names are those of .NET, for example `linux-x64`, `linux-arm64`, `osx-arm64`,
  `osx-x64` and `win-x64`. Without `--runtime` the current platform is used.
- Run it again to update the tools; the web application downloads missing tools itself on startup
  unless `ExiftoolSkipDownloadOnStartup`, `FfmpegSkipDownloadOnStartup` or
  `GeoFilesSkipDownloadOnStartup` is set to `true`, see the
  [web application settings](../../starsky/starsky/readme.md#recommend-settings).
- Use this tool when the server has no internet access at startup: download the tools on a
  machine that has, and copy the `DependenciesFolder` to the server.
- Use `--verbose` to show more output and `--help` for the options.
