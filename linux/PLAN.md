# Starsky Desktop (Linux) — Plan

Status: **draft**
Targets: **Fedora Workstation, Ubuntu, Linux Mint** (x64 first, arm64 later)
Stack: **Rust + GTK4 + libadwaita + WebKitGTK 6.0**, distributed as **Flatpak** (primary) and `.deb` / `.rpm` (secondary)

The existing macOS (`mac/`) and Windows (`windows/`) apps stay as they are. The Linux app is a third, independent shell around the same ASP.NET Core backend. All business logic stays in the backend; the shell only displays and interacts. Behaviour is specified by `mac/SPEC.md` and `windows/SPEC.md`.

## 1. Goals and non-goals

Goals
- Native look and feel on GNOME (Fedora, Ubuntu); acceptable on Cinnamon (Mint).
- Same two modes as the other apps: **Local** (bundled backend as a child process) and **Remote** (user-configured URL).
- Dependencies that are maintained for the long term (GNOME Foundation projects, gtk-rs, Flatpak).
- Feature parity with the Windows app for a first stable release.

Non-goals
- Replacing the macOS or Windows apps.
- KDE/Qt-native integration.
- A custom self-updater (updates come from Flathub and the distro package managers).
- A system tray (not native on GNOME).

## 2. Decisions

| Topic | Decision | Reason |
|---|---|---|
| Toolkit | GTK4 + libadwaita | Native on GNOME, long-lived GNOME Foundation projects |
| Web view | WebKitGTK 6.0 (`webkit6`) | GNOME's own embedded browser |
| Language | Rust (`gtk4-rs`, `libadwaita-rs`) | Best-maintained GTK4 bindings; used widely by GNOME Circle apps |
| Distribution | Flatpak first | GNOME runtime bundles GTK4, libadwaita and WebKitGTK, so distro versions don't matter |
| Native packages | `.deb`, `.rpm` | For users who don't use Flatpak; needs `webkitgtk-6.0` |
| Updates | Flathub / package manager | No in-app updater |
| Backend | Self-contained `linux-x64` build already produced by CI | Same as Local mode on the other platforms |

Open items to verify before committing (not checked yet):
- Maintenance state and release cadence of the `webkit6` Rust crate.
- Minimum supported distro versions: `webkitgtk-6.0` exists on Ubuntu 24.04 / Mint 22 and current Fedora, but not Ubuntu 22.04 / Mint 21 (Flatpak covers those).
- Repo policy for adding a Rust toolchain (CLAUDE.md says to avoid new dependencies; a new app head is the intended exception).

## 3. Repository layout

```
linux/
  PLAN.md
  SPEC.md                    # written in phase 1, mirrors windows/SPEC.md
  Cargo.toml                 # workspace
  crates/
    starsky-core/            # platform-neutral logic + unit tests, no GTK
    starsky-gtk/             # GTK4/libadwaita UI, GApplication
  data/                      # .desktop, icons, AppStream metainfo, GSettings schema if used
  po/                        # gettext (en, nl)
  packaging/
    flatpak/                 # manifest
    deb/ rpm/                # cargo-deb / cargo-generate-rpm config
```

Keep `starsky-core` free of GTK so it is testable on any CI runner. Follow the repo conventions: no mocks, hand-written fakes (`Fake*`) next to the tests, comments explain why.

## 4. Service mapping

| Windows service | Linux implementation |
|---|---|
| `ApplicationPaths` | XDG dirs: `~/.config`, `~/.local/share`, `~/.local/state`; Flatpak maps these automatically |
| `SettingsService` | JSON settings file (same schema as `settings.json`, incl. `Language`) |
| `BackendService`, `PortFinder` | Spawn `runtime-starsky-linux-x64/starsky`, free port, poll `/api/health`, 60 s timeout, check `/api/health/version`, stop on exit |
| `RemoteUrlValidator`, `RoutePersistenceService`, `NavigationService` | Port logic 1:1, cover with the same test cases |
| `FileWatcherService` | `Gio.FileMonitor` (inotify) |
| `MountWatcherService` | `Gio.VolumeMonitor` |
| `ExternalLauncher`, `FileEditService`, `FileDownloadService` | `Gio.AppInfo` and the OpenURI / file chooser portals; download to temp then open with default app |
| `LanguageService` | gettext, system locale with override in Settings (System default, English, Nederlands) |
| `WindowManager` + saved window state | Multiple `AdwApplicationWindow`s; persist size/position/maximized |
| `UpdateService`, `AppcastChecker` | Not ported; show current version in About only |
| Single instance | `GtkApplication` (D-Bus) |
| Logging | Daily log file in the XDG state dir, same format as the other apps |

## 5. Phases

### Phase 0 — Feasibility spike (about 1 week)
- A libadwaita window with a WebKitGTK view loading `http://localhost:{port}`.
- Launch the Linux backend as a child process, wait for `/api/health`.
- Minimal Flatpak manifest that bundles the backend and runs it as a sidecar, with a photo folder granted via `--filesystem`.
- Test on Fedora (GNOME/Wayland), Ubuntu (GNOME) and Mint (Cinnamon/X11); WSLg only for the inner dev loop.
- **Exit criteria:** UI loads in all three desktops from the Flatpak; backend stops when the window closes; decision on the open items in section 2.

### Phase 1 — Core (about 1.5 weeks)
- `starsky-core`: paths, settings, port finder, backend lifecycle, URL validation, route persistence, logging.
- Port the relevant test cases from `windows/starsky.Tests` and `mac/starskyTests`.
- Write `linux/SPEC.md` (derive from `windows/SPEC.md`, note deliberate differences).

### Phase 2 — Main window and modes (about 2 weeks)
- Splash, main window with web view, error window, Settings (Local/Remote, URL, language), About.
- Multi-window, window state, last-route restore.
- Hamburger primary menu (no menu bar) with the equivalents of File / Edit / View / Help.
- Download-and-open-in-external-app flow.

### Phase 3 — System integration (about 1 week)
- Mount watching and file watching, including handling of the inotify watch limit.
- Notifications, dark mode via libadwaita, accessibility labels on controls without visible text.
- Localization en/nl with a test that fails on missing keys or mismatched placeholders (same rule as Windows).

### Phase 4 — Packaging and CI (about 1.5 weeks)
- Flatpak manifest ready for Flathub; `.deb` and `.rpm` with `webkitgtk-6.0` dependency.
- `.desktop`, icons, AppStream metainfo, URL/MIME handling.
- CI: build on Ubuntu, unit tests via `cargo test`, `.rpm` smoke test in a Fedora container, backend `linux-x64` artifact reused from `desktop-release-on-tag-native.yml`.
- Release on tag, same trigger as the other desktop apps.

### Phase 5 — Hardening and release (about 1 week)
- Manual test pass on real Fedora, Ubuntu and Mint desktops (Hyper-V or hardware), X11 and Wayland.
- Docs in `documentation/docs/` (install per distro, Flatpak permissions, troubleshooting).
- `history.md` row ending with the PR number, as required by CLAUDE.md.

Estimated total: **6–9 weeks** for one developer (estimate, not measured). A first release can drop `.deb`/`.rpm` and ship Flatpak only to save about a week.

## 6. Risks

| Risk | Mitigation |
|---|---|
| WebKitGTK rendering differs from WebView2/WKWebView | Phase 0 test of the React app on all targets; keep the clientapp free of engine-specific code |
| Flatpak sandbox blocks photo folders, mounts or external apps | Decide permissions in phase 0; use portals where possible |
| WebKitGTK package differs per distro | Flatpak as primary channel; pin `webkitgtk-6.0` for native packages |
| GNOME runtime EOL every ~1 year | Plan one or two runtime bumps per year in the maintenance budget |
| Libadwaita looks GNOME-styled on Cinnamon | Accept; still closer to native than Qt or Electron |
| `webkit6` crate maintenance | Verify in phase 0; fallback is direct GObject bindings via `gir` |
| Rust is a third language in the repo | Keep `starsky-core` small, documented and tested |
| inotify limits / `/mnt/c` in WSL give false failures | Keep test photos on the Linux filesystem; verify on real desktops |

## 7. Definition of done

- Local and Remote modes work on Fedora, Ubuntu and Mint from the Flatpak.
- Feature parity with the Windows app, minus the in-app updater and tray.
- Unit tests in CI; manual test matrix signed off.
- Flatpak published (Flathub or own remote); `.deb` and `.rpm` attached to the GitHub release.
- `linux/SPEC.md`, user documentation and `history.md` updated.
