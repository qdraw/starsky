# Starsky Desktop (Linux) — phase 0 spike

See [PLAN.md](PLAN.md). This spike proves the riskiest parts: a libadwaita + WebKitGTK window,
starting the Linux backend as a child process (Local mode), and a Flatpak manifest.

## Run in WSL (WSLg) — inner dev loop

Keep the repo and test photos on the Linux filesystem; inotify does not work reliably on `/mnt/c`.

```bash
bash scripts/setup-wsl-ubuntu.sh        # once: apt packages + rustup
cargo test -p starsky-core              # GTK-free unit tests
STARSKY_BACKEND=/path/to/runtime-starsky-linux-x64/starsky \
STARSKY_STORAGE_FOLDER=/mnt/c/data/testcontent cargo run -p starsky-gtk
```

Users normally set the photo folder in the web app (Application Settings); the backend stores it.
`STARSKY_STORAGE_FOLDER` is a developer override (backend key `app__storageFolder`) that takes
precedence over that choice. The backend's own default folder is read-only in Flatpak. A folder under
`/mnt/c` works for a smoke test, but inotify events do not fire there, so file watching is not
representative.

The backend is built from the repo root with `build.ps1 -runtime linux-x64 -no-unit-tests`
(or `build.sh --runtime linux-x64 --no-unit-test`).

## Feature status against the macOS app (`mac/SPEC.md`)

Done: Local and Remote mode, connection settings window (URL validation), settings
and route persistence (`settings.json`, same schema as Windows), navigation policy
(allowed origins stay in-app, others open in the system browser, `target=_blank` opens a new
window), multiple windows with restore of route and size, backend health wait and one automatic
restart, file download and open in the default app (Remote), file watcher on the temp folder,
daily log file, hamburger menu and shortcuts, user agent `starsky/<version>`.

Language: English and Dutch (`core/src/i18n.rs`, checked at compile time), chosen in the settings
window or from the system locale; the language applies after a restart.

Not done: MountWatcher (the macOS one is a launchd agent; the Linux plan uses `Gio.VolumeMonitor`),
window position
(Wayland does not expose it), in-app updates (by design, see PLAN.md), Flatpak/deb/rpm CI.
Verified only in WSLg with a fake backend; not checked visually.

## .deb and .rpm (GitHub releases)

The `build_linux_desktop` job in `.github/workflows/desktop-release-on-tag-native.yml` builds
`starsky-linux-x64-desktop.deb` and `.rpm` and attaches them to the release on a `v*` tag. They need
Ubuntu 24.04 / Linux Mint 22 or a current Fedora (`webkitgtk-6.0`). Package settings are in
`crates/starsky-gtk/Cargo.toml`, the backend lands in `/usr/lib/starsky/runtime-starsky-linux-x64`.

To build locally, unzip `starsky-linux-x64.zip` into `linux/runtime-starsky-linux-x64/`, then:

```bash
cargo build --release -p starsky-gtk
cargo deb --no-build -p starsky-gtk
cargo generate-rpm -p crates/starsky-gtk
```

## Flatpak

The sandbox has `--filesystem=host` (read-write), because the user can pick any folder in the web
app and the backend opens it. Flathub review will want that justified.

See the header of `packaging/flatpak/nl.qdraw.starsky.yml`.

## Feature flags needed (found while building)

- `gtk4` needs `v4_10` in this crate: `webkit6` 0.6.1 uses `gtk::Accessible` without enabling it.
- `libadwaita` needs `v1_4` for `ToolbarView`.

## Spike status

Verified in WSL (Ubuntu 26.04, GTK 4.22, libadwaita 1.9, WebKitGTK 2.52) with WSLg:
`cargo test -p starsky-core` (9 tests, 0 failures in 100 runs), app builds, backend starts and
`/api/health` returns 200, WebKit web and network processes run and connect to the backend.
Not verified: the window contents visually, the Flatpak build, Fedora, Mint, X11.

## Spike exit criteria (from PLAN.md)

- UI loads from the Flatpak on Fedora (GNOME), Ubuntu (GNOME) and Mint (Cinnamon).
- Backend stops when the shell ends: `Backend::drop` on a normal exit, and `PR_SET_PDEATHSIG`
  for SIGTERM/SIGKILL/crash (verified in WSL). The backend must be spawned from the main thread,
  because the kernel ties that signal to the spawning thread.
- Decide the open items in PLAN.md section 2.
  - `webkit6` crate is maintained: 0.6.1, updated 2026-03-11, hosted on gitlab.gnome.org/World/Rust.
  - `gtk4` 0.11, `libadwaita` 0.9 and `webkit6` 0.6 are mutually compatible (all depend on gtk4 ^0.11).
