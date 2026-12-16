---
sidebar_position: 20
---

# Sandboxed plugins (WebAssembly)

Starsky can run small plugins that are compiled to WebAssembly (Wasm). This first version has one
use case: **after a photo is imported, a plugin can suggest tags.** The tags are saved in the
existing `SuggestedTags` field (the same field AI suggestions use) and, by default, also written as
real tags on the photo (see below). With `WriteTagsToPhoto=false` nothing is written at all and the
suggestions are only readable from memory through an API. A plugin can not change anything else: not the colour class,
title or description, and not the photo pixels.

Plugins are **off by default**. There is no marketplace, no plugin upload and no plugin user
interface: an administrator puts a plugin on the disk of the server and lists it in the settings.

## Enable a plugin

```bash
app__Plugins__Enabled=true
# optional, default true: write the suggested tags to the photo.
# false: nothing is written, suggestions are only in memory (GET /api/plugins/suggestions)
app__Plugins__WriteTagsToPhoto=true
app__Plugins__Items__0__ManifestPath=/data/starsky-plugins/example-tagger/plugin.json
```

Or in `appsettings.patch.json`:

```json
{
  "app": {
    "Plugins": {
      "Enabled": true,
      "Items": [
        { "ManifestPath": "/data/starsky-plugins/example-tagger/plugin.json", "Enabled": true }
      ]
    }
  }
}
```

- `Enabled` (master switch) is `false` by default. When it is off nothing is loaded and no work
  is done for an import.
- Only the listed manifests are loaded (no folder scanning). The path must be absolute.
- A plugin that is invalid is logged and skipped; Starsky still starts and the other plugins load.
- Plugins are loaded once at startup. Restart Starsky after a change.

## The manifest (`plugin.json`)

```json
{
  "schemaVersion": 1,
  "id": "example-tagger",
  "version": "1.0.0",
  "wasm": "plugin.wasm",
  "event": "photo.imported.v1",
  "method": "suggest_tags"
}
```

| Field           | Rules                                                                              |
|-----------------|------------------------------------------------------------------------------------|
| `schemaVersion` | must be `1`                                                                        |
| `id`            | `^[a-z0-9][a-z0-9._-]{0,63}$`, unique                                              |
| `version`       | semantic version, for example `1.0.0`                                              |
| `wasm`          | a plain file name ending in `.wasm`, in the same folder as the manifest. No paths, no links |
| `event`         | `photo.imported.v1` (the only supported event)                                     |
| `method`        | name of the exported function that handles the event                               |

One manifest binds exactly one event to exactly one method. Unknown properties are an error, so a
typo is never silently ignored. The manifest is at most 16 KiB.

## What a plugin receives and returns

The module has to follow this contract. There are no imports (see the sandbox below).

| Export                              | Meaning                                                      |
|-------------------------------------|--------------------------------------------------------------|
| `memory`                            | the linear memory (32-bit)                                   |
| `alloc(size: i32) -> i32`           | returns a pointer; the host copies the event there           |
| `<method>(ptr: i32, len: i32) -> i64` | returns `(outPtr << 32) \| outLen`, a UTF-8 JSON result    |

**Event** (`photo.imported.v1`, JSON, camelCase). New optional fields can be added without a new
version; anything else gets a new event name.

```json
{
  "schemaVersion": 1,
  "event": "photo.imported.v1",
  "eventId": "6f1c...",
  "occurredAtUtc": "2025-01-01T10:00:00Z",
  "photo": {
    "fileHash": "ABCDEF...",
    "filePath": "/2025/01/20250101_100000.jpg",
    "fileName": "20250101_100000.jpg",
    "imageFormat": "jpg",
    "imageWidth": 4000,
    "imageHeight": 3000,
    "dateTime": "2025-01-01T10:00:00",
    "make": "Sony",
    "model": "A7",
    "title": "",
    "description": "",
    "tags": ["beach"]
  }
}
```

The event has no GPS location and no host file paths. `description` is cut at 1000 characters and
`tags` at 100 items. The photo bytes are not passed.

**Result** (JSON):

```json
{ "schemaVersion": 1, "tags": ["sunset", "sea"] }
```

The whole result is rejected (nothing is stored) when it is not valid JSON, has other members,
has another `schemaVersion`, has more than `MaxTagsPerResult` (20) tags, a tag that is empty,
longer than `MaxTagLength` (64), contains a control character, a comma or a semicolon. Tags are
trimmed and duplicates (case-insensitive) are removed.

## The sandbox

Every event runs in a fresh Wasm instance (no state is kept between photos) in
[Wasmtime](https://wasmtime.dev). The host gives the plugin **nothing**:

- no WASI: no filesystem, no environment variables, no clock, no random, no stdout
- no network and no sockets
- no credentials, no access to the Starsky database or settings
- no host functions of any kind

A module that declares any import is refused when loading (`capability-denied`), so a plugin that
needs a capability can not start at all. An empty linker is used as a second guard.

### Capabilities

A manifest may list `"capabilities": ["name", ...]` (optional, empty by default). A capability is
something the sandbox would hand to the plugin on top of the nothing above. The rules:

- Asking is not getting: the administrator grants each capability per plugin with
  `app__Plugins__Items__0__GrantedCapabilities__0=name`.
- A plugin that asks for a capability that is not granted is not loaded (`capability-denied`).
- A plugin that asks for a capability this version of Starsky does not have is not loaded either,
  even when it is granted.
- **This version provides no capabilities.** The framework is there so a later version can add
  one together with its host function and a security review; until then a plugin that lists any
  capability is refused.

| Limit (`app__Plugins__...`) | Default  | Hard maximum | What happens when exceeded                     |
|-----------------------------|----------|--------------|------------------------------------------------|
| `MaxExecutionMilliseconds`  | 2000     | 30000        | the run is interrupted (`timeout`)             |
| `MaxFuel`                   | 200000000| -            | CPU budget, roughly instructions (`out-of-fuel`) |
| `MaxMemoryBytes`            | 16 MiB   | 256 MiB      | memory.grow is refused / module does not start (`memory-limit`) |
| `MaxInputBytes`             | 16 KiB   | 1 MiB        | event not sent (`input-too-large`)             |
| `MaxOutputBytes`            | 16 KiB   | 1 MiB        | result rejected (`output-too-large`)           |
| `MaxWasmFileBytes`          | 5 MiB    | 50 MiB       | plugin is not loaded                           |

Values of zero or less use the default, values above the hard maximum are clamped. The stack is
limited to 512 KiB, a stack overflow is a trap. Runs of one plugin are executed one at a time.

## When does a plugin run?

The event is raised at the **completion point of an import**: `Import.Importer` for a single
file, after the file is copied, the item is in the database, the exif/xmp data is read and
`UpdateTransformations` (for example the color class) is applied. The event is only *queued*
on a **separate queue just for plugins** (`IPluginBackgroundTaskQueue`, queue name `Plugins`, job
type `Plugin.PhotoImported.v1`) with its own worker. A slow plugin therefore never delays
syncs, metadata updates or imports that use the update queue, and an import never waits for a
plugin. Plugin jobs run one at a time. The backend follows the normal queue settings, for example
`app__Queue__Queues__Plugins=Database` (default: the `app__Queue__Default` backend, in memory).

Triggers are domain events that Starsky raises at the point where something completed. Existing
queue job types (`Import.v1`, `GeoSync.v1`, ...) are commands and can not be used as triggers:
they are queued before the work is done and do not carry the photo metadata. Plugin jobs are
never raised from a plugin result.

Covered (all of them go through `Import.Importer` in the running web application):

- import from the web UI (`/api/import`, runs as the queued job `ImportBackgroundJobHandler`)
- `/api/import/fromUrl`
- cloud import (`CloudImportService`)

Not covered:

- the command line tools (`starskyimportercli`, `starskymountwatchercli`, ...). They have no
  background queue worker and never load plugins, so nothing is raised there. The mount watcher
  (camera card import) only exists as a command line tool, so it is not covered either.
- `/api/upload`: it does not use the import service (it preflights and copies the file itself),
  so no event is raised for uploads.
- imports with `IndexMode` off (nothing is stored in Starsky),
- files that are skipped (already imported, errors) because they are not imported,
- files that are added by a sync of the folder, or by a metadata update. That is not an import.

### Failures never affect the import

The event is queued after everything of the import is done and inside a `try/catch`; a failing
queue, a broken plugin, a timeout or invalid output is logged and recorded as failed. It does not
undo the import, change the import status, or fail the request.

### No repeated runs

- A plugin result only changes `SuggestedTags` and `Tags`, through the normal metadata update. That
  does not raise a plugin event (plugins only run for an import), so a plugin can not trigger itself
  or another plugin.
- Each (plugin, photo hash) pair runs at most once while its entry exists, also when it failed:
  a failing plugin is not retried for the same photo.
- Identical queued events in one batch are merged by the queue.

## Where the suggestions go

After a valid result two things happen, in this order:

1. The tags are merged into `FileIndexItem.SuggestedTags` (comma separated, database only,
   maximum 1024 characters). It is a normal field, so the suggestions are read with the existing
   authenticated APIs that return a photo (for example `/api/info`) and they are persistent.
2. Unless `app__Plugins__WriteTagsToPhoto=false`, the same tags are added to the photo as real tags.
   This uses the normal metadata update that `/api/update` uses (`IMetaUpdateRunner`, append mode):
   the database `Tags`, the file/xmp sidecar through ExifTool, and a notification to the open
   clients. Existing tags are kept.

Rules for both:

- A tag the photo already has (`Tags`) or that the user rejected (`RejectedTags`) is not added to
  the tags. (Rejected tags are also not added to `SuggestedTags`.) Compared case-insensitive.
- Existing suggestions are kept and duplicates are not added. Suggestions that do not fit in the
  1024 characters are dropped whole.
- The photo is looked up by path and the hash must match the event. When the photo is gone or
  was replaced in the meantime, nothing is written (`photo-not-found`).
- Writing the tags is a normal metadata update, so it follows its rules: a read only folder or a
  format that can not be written fails, then it is logged and the tags stay in `SuggestedTags` only.
- The metadata update does not raise a plugin event and the plugin only runs on import, so writing
  the tags can not start another plugin run.
- `ImageClassificationModel` and `ImageClassificationGeneratedAt` are not changed.
- Set `WriteTagsToPhoto=false` for no writes at all, see the next section.

### With `WriteTagsToPhoto=false`

Nothing is written to the database or to the file: not `SuggestedTags`, not `Tags`. The tags are
only kept in memory and read with an authenticated API:

```
GET /api/plugins/suggestions?f=/2025/01/20250101_100000.jpg
```

It returns a list, one item per plugin (empty when there are none yet):

```json
[
  {
    "pluginId": "example-tagger",
    "pluginVersion": "1.0.0",
    "fileHash": "ABCDEF...",
    "filePath": "/2025/01/20250101_100000.jpg",
    "status": "Succeeded",
    "errorCode": null,
    "tags": ["needs-review"],
    "createdUtc": "...",
    "expiresUtc": "..."
  }
]
```

`status` is `Pending`, `Succeeded` or `Failed`. `errorCode` is a short code (`timeout`, `trap`,
`invalid-output`, ...) and never contains plugin output. `400` when `f` is empty or longer than
1024 characters. The API also works when `WriteTagsToPhoto` is on, then it shows the same
tags that were written.

### What is kept in memory

A bounded in-memory store of runs (plugin, photo hash, pending/succeeded/failed, the tags and an
error code). It is used for the 'run at most once' rule and as the only place for the suggestions
when `WriteTagsToPhoto` is false.

- An entry lives for `ResultTimeToLiveMinutes` (default 1440 = 24 hours, maximum 7 days).
- At most `MaxStoredResults` entries (default 1000, maximum 100000); the oldest are evicted first.
- **After a restart the store is empty.** With `WriteTagsToPhoto=false` the suggestions are then
  gone, a photo is only handled again when it is imported again. If the queue backend is
  persistent (database/RabbitMQ), an event that was still queued runs after the restart. With
  `WriteTagsToPhoto=true` a repeated run is harmless because duplicates are not added.

## Supported platforms

The runtime is the Bytecode Alliance `Wasmtime` NuGet package (50.0.1), which ships a native
library (`libwasmtime`). It was checked what the package contains and Starsky's targets:

| Starsky target     | Wasmtime native library          | Status                       |
|--------------------|----------------------------------|------------------------------|
| `win-x64`          | `runtimes/win-x64/native`        | supported                    |
| `linux-x64` (glibc, Docker image `aspnet`) | `runtimes/linux-x64/native` | supported |
| `linux-arm64` (glibc) | `runtimes/linux-arm64/native` | supported                    |
| `osx-arm64`        | `runtimes/osx-arm64/native`      | supported, the unit tests ran here |
| `osx-x64`          | `runtimes/osx-x64/native`        | in the package, **not run** in this change |
| `win-arm64`        | `runtimes/win-arm64/native`      | in the package, not a Starsky release target, not run |
| `win-x86`, 32-bit ARM, `linux-musl` (Alpine) | -        | **not supported**: no native library in the package. Plugins stay off, enabling them makes the load fail with an error in the log |

Notes:

- Only the native libraries of the Runtime Identifier that is published are copied. The
  platform independent `starsky-generic-netcore` build contains all of them, which makes it
  roughly 140 MB bigger uncompressed. The feature itself is off by default but the library is
  part of the application either way.
- Only the Linux x64/arm64 and macOS arm64/Windows x64 libraries were verified to be in the package.
  Only macOS arm64 was executed, the other targets were not run on real hardware here. Run
  the plugin tests (`dotnet run --project starskytest/starskytest.csproj -- --filter "FullyQualifiedName~starsky.foundation.plugins"`) on a target before relying on it.

## Example plugins

Both live in `starsky/starsky.foundation.plugins/examples/<name>/` and consist of `plugin.wat`
(source, Wasm text format), `plugin.wasm` (compiled) and `plugin.json`. A test checks that each
`plugin.wasm` is exactly the compiled `plugin.wat`.

- `example-tagger`: the smallest possible plugin. Suggests `needs-review` for photos without
  tags and `already-tagged` for photos that have tags.
- `screenshot-panorama-tagger`: a useful first plugin. It reads `fileName`, `imageWidth` and
  `imageHeight` from the event and suggests
  - `screenshot` when the file name contains "screenshot" (any case; the folder name does not count)
  - `panorama` when the width is at least 2.5 times the height

  It can return neither, one or both tags. Enable it with
  `app__Plugins__Items__0__ManifestPath=/path/to/screenshot-panorama-tagger/plugin.json`.

Build the binary from the source with one of

```bash
wasm-tools parse plugin.wat -o plugin.wasm
```

```bash
wat2wasm plugin.wat -o plugin.wasm
```

Any language that compiles to a module with the exports above and **no imports** can be used. Be
careful with toolchains that add WASI by default (for example a plain Rust `wasm32-wasi` build):
those modules import functions and are refused. Build for `wasm32-unknown-unknown` (`no_std`) or
a target that does not import anything.

## How this relates to Immich

Immich was studied for the idea (event triggers, a plugin manifest, Wasm modules per plugin). The
design here is intentionally smaller and stricter: Immich runs plugins on
[Extism](https://extism.org) with WASI and host functions that let a workflow change assets;
Starsky v1 has no host functions at all, a single event-to-method binding, and results are tags that are
added to `SuggestedTags` and (switchable) to the photo. Nothing of Immich's code was used.

## Not in this version

No marketplace or plugin upload, no UI for plugins, no writes other than tags, no other events
than `photo.imported.v1`, no more than one method per plugin, no persistent results, no plugin
hot reload.
