---
sidebar_position: 20
---

# Sandboxed plugins (WebAssembly)

Starsky can run small plugins that are compiled to WebAssembly (Wasm). This first version has one
use case: **after a photo is imported, a plugin can suggest tags.** The suggestions are available
through an authenticated API. Starsky never changes the photo, its metadata or its sidecar files
because of a plugin.

Plugins are **off by default**. There is no marketplace, no plugin upload and no plugin user
interface: an administrator puts a plugin on the disk of the server and lists it in the settings.

## Enable a plugin

```bash
app__Plugins__Enabled=true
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
on the existing background queue (`IUpdateBackgroundTaskQueue`, job type
`Plugin.PhotoImported.v1`). The plugin runs later on the queue worker, so an import never waits
for a plugin.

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

- A plugin result is only stored in the suggestion store. Nothing writes to the photo or the
  index, and no event is raised from a result, so a plugin can not trigger itself or another plugin.
- Each (plugin, photo hash) pair runs at most once while its entry exists, also when it failed:
  a failing plugin is not retried for the same photo.
- Identical queued events in one batch are merged by the queue.

## The API

```
GET /api/plugins/suggestions?f=/2025/01/20250101_100000.jpg
```

Requires a signed in user (like the other API's). Returns a list, one item per plugin (empty
when there are none yet):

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
1024 characters.

### Lifetime and restarts

- Suggestions are kept **in memory only**, per (plugin, photo).
- An entry lives for `ResultTimeToLiveMinutes` (default 1440 = 24 hours, maximum 7 days).
- At most `MaxStoredResults` entries (default 1000, maximum 100000) are kept; when full the
  oldest entry is evicted first. Failed and pending entries count too.
- **After a restart the store is empty.** Suggestions are not recreated for old photos, a photo is
  only handled again when it is imported again. If the queue backend is persistent
  (database/RabbitMQ) an event that was still queued runs after the restart.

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

## Example plugin

`starsky/starsky.foundation.plugins/examples/example-tagger/` contains a plugin in the Wasm text
format: `plugin.wat` (source), `plugin.wasm` (compiled) and `plugin.json`. It suggests
`needs-review` for photos without tags and `already-tagged` for photos that have tags.
A test checks that `plugin.wasm` is exactly the compiled `plugin.wat`.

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
Starsky v1 has no host functions at all, a single event-to-method binding, and results are only
suggestions that a user has to apply. Nothing of Immich's code was used.

## Not in this version

No marketplace or plugin upload, no UI for plugins, no automatic writes to metadata, no other events
than `photo.imported.v1`, no more than one method per plugin, no persistent results, no plugin
hot reload.
