# Starsky Desktop (Linux) — phase 0 spike

See [PLAN.md](PLAN.md). This spike proves the riskiest parts: a libadwaita + WebKitGTK window,
starting the Linux backend as a child process (Local mode), and a Flatpak manifest.

## Run in WSL (WSLg) — inner dev loop

Keep the repo and test photos on the Linux filesystem; inotify does not work reliably on `/mnt/c`.

```bash
bash scripts/setup-wsl-ubuntu.sh        # once: apt packages + rustup
cargo test -p starsky-core              # GTK-free unit tests
STARSKY_BACKEND=/path/to/runtime-starsky-linux-x64/starsky cargo run -p starsky-gtk
```

The backend is built from the repo root with `build.ps1 -runtime linux-x64 -no-unit-tests`
(or `build.sh --runtime linux-x64 --no-unit-test`).

## Flatpak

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
