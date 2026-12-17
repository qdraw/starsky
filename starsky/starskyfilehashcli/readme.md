# File Hash Cli

## List of [Starsky](../../readme.md) Projects

* [By App documentation](../../starsky/readme.md) _database photo index & import index project_
    * [starsky](../../starsky/starsky/readme.md) _web api application / interface_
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
    * [starskyAdminCli](../../starsky/starskyadmincli/readme.md)  manage user accounts
    * [starskySynchronizeCli](../../starsky/starskysynchronizecli/readme.md)  _check if disk changes
      are updated in the database_
    * [starskyThumbnailCli](../../starsky/starskythumbnailcli/readme.md)  _speed web performance by
      generating smaller images_
    * [starskyThumbnailMetaCli](../../starsky/starskythumbnailmetacli/readme.md)  create small thumbnails from the embedded preview
    * __[starskyFileHashCli](../../starsky/starskyfilehashcli/readme.md)  print the FileHash of files__
    * [Starsky Business Logic](../../starsky/starskybusinesslogic/readme.md) _business logic
      libraries (.NET)_
    * [starskyTest](../../starsky/starskytest/readme.md)  _mstest unit tests (for .NET)_
* [starsky-tools](../../starsky-tools/readme.md) _nodejs tools to add-on tasks_
* [Starsky Desktop](../../readme-desktop.md) _Desktop Application_
    * [Download Desktop App](https://docs.qdraw.nl/download/) _Windows and macOS version_
* [Changelog](../../history.md) _Release notes and history_

## starskyFileHashCli docs

Prints the Starsky **FileHash** (base32 MD5) of files, using the same `FileHash` class as the web
application. Use it to look up the hash of a file or to verify a port of the algorithm in another
language. The algorithm is described in the
[FileHash specification](../../documentation/docs/developer-guide/flows/file-hash.md).

The CLI does not use the database or the app settings, so it can run without any configuration.

### Usage

```sh
starskyfilehashcli [options] <file-or-directory>...
```

| Option | Description |
| --- | --- |
| `--mode subpath\|host\|both` | Storage back-end used to read the file, default `subpath`. `subpath` zero-pads the prefix (as used in the library), `host` does not (as used for full host paths). `both` prints both. |
| `-r`, `--recursive` | Include files in sub directories (directories are not recursive by default) |
| `--json` | Output a JSON array instead of tab separated lines |
| `-h`, `--help` | Show the help |
| `--version` | Show the version |

### Output

Tab separated: `mode`, `hash`, `real`, `path`.

```text
subpath	L2L5CBP7HTYSIH45NGSG3CJF3Q	true	/Users/me/Pictures/video.mp4
```

`real` is `false` when the hash is a random fallback (the file is missing or hashing timed out).

### Exit codes

| Code | Meaning |
| --- | --- |
| 0 | all files have a real hash |
| 1 | a file is missing or has no real hash |
| 2 | invalid arguments |

### Run from source

```sh
dotnet run --project starsky/starskyfilehashcli -- --mode both -r ~/Pictures
```
