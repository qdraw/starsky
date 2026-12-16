---
description: "Install the Starsky desktop app on macOS with the universal build for Apple Silicon and Intel Macs, and learn how updates and permissions work."
title: "Install the Starsky Desktop App on macOS"
sidebar_label: "Desktop macOS"
---

# Desktop macOS

# Download page

Download the universal build. It is the default and runs on both Apple Silicon and Intel Macs, so
you don't need to know which processor your Mac has.

[![Download options](../../assets/getting-started-desktop-desktop-macos-download-options.jpg)](https://docs.qdraw.nl/download)

Open the dmg file from downloads:

- `starsky-mac-universal-desktop.dmg` - works on Apple Silicon and Intel Macs (default)

<details>
<summary>Optional: Apple Silicon or Intel only downloads</summary>

If you prefer a smaller download for your processor, there are builds for a single architecture:

- `starsky-mac-arm64-desktop.dmg` - Apple Silicon Macs
- `starsky-mac-x64-desktop.dmg` - Intel Macs

To find out which processor your Mac has, click on the Apple logo in the top-left corner of your
screen, then select "About This Mac." In the window that pops up, it will tell you which type of
processor your Mac has. If you bought your Mac recently (after 2020), it's more likely to be an
Apple Silicon Mac. If it's an older model, it's probably an Intel Mac.

An Intel Mac uses processors made by Intel. An Apple Silicon Mac uses processors designed by Apple
itself, known as Apple Silicon chips.

</details>

![Step 1](../../assets/getting-started-desktop-desktop-macos-install-1.jpg)

## Installer step 2

Drag the Starsky App into Applications

![Step 2](../../assets/getting-started-desktop-desktop-macos-install-2.jpg)

## Wait for the installer is done

![Step 3](../../assets/getting-started-desktop-desktop-macos-install-3.jpg)

<details>
<summary>Developers only: self-built or older versions that macOS refuses to open</summary>

Releases are signed with a Developer ID certificate and notarized by Apple, so no extra steps are
needed. If you use an older or self-built version and macOS reports that the app is damaged or from
an unidentified developer, open Terminal and sign it locally and remove the quarantine flag:

```
codesign --force --deep -s - /Applications/Starsky.app && xattr -rd com.apple.quarantine /Applications/Starsky.app
```

</details>

## Installer is done

Click on Applications and open the App there

> Note: Do NOT open the application inside the DMG file this does not work

![Step 4](../../assets/getting-started-desktop-desktop-macos-install-4.jpg)

## It runs

See the [First Steps in the Getting Started Guide](../first-steps.md) for more info on how to setup
the storage folder

## Connection modes

The macOS app supports two modes, switchable in the connection settings (**Starsky → Connection Settings…**, `Cmd+,`):

- **Local** (default) — starts the bundled Starsky server on a free port on your Mac; no login is required (intended for single-user desktop use)
- **Remote** — connects to an existing Starsky server URL; the bundled server is not started and full authentication applies. The server must be reachable and answer on `/api/health`

Application settings of the web interface itself are opened with `Cmd+Shift+K`.

## Automatic updates

The app checks for updates on startup (using Sparkle) and prompts you when a new version is available. You can postpone the update; the prompt is suppressed for 4 days after dismissing it. Update checking can be disabled in the connection settings (**Check for updates**). When MountWatcher is enabled it is stopped before an update is installed.

## Keyboard shortcuts

| Shortcut | Action |
|---|---|
| `Cmd+N` | Open a new window |
| `Cmd+W` | Close the window |
| `Cmd+Shift+R` | Reload all windows |
| `Cmd+E` | Edit the current file in the external editor |
| `Cmd+,` | Connection settings |
| `Cmd+Shift+K` | Application settings |

## Data locations

| Purpose | Path |
|---|---|
| Settings | `~/Library/Application Support/starsky/settings.json` |
| Server settings | `~/Library/Application Support/starsky/appsettings.json` and `appsettings.local.json` |
| Logs | `~/Library/Application Support/starsky/logs/` |
| Database (local mode) | `~/Library/Application Support/starsky/starsky.db` |
| Thumbnails (local mode) | `~/Library/Application Support/starsky/thumbnailTempFolder/` |
| Temp files (local mode) | `~/Library/Caches/starsky/tempFolder/` |

## MountWatcher (automatic SD card import)

The macOS desktop app includes optional support for **MountWatcher** — a background service that automatically imports photos when a camera SD card is connected.

To enable it, open the Starsky menu bar icon and choose **MountWatcher → Enable MountWatcher**. The menu shows the current service status each time it opens.

The preference is saved and survives restarts and automatic updates.

See the [MountWatcher CLI feature page](../../features/import/mountwatchercli.md) for full details on how MountWatcher works and its configuration options.

[![Storage Folder Assets](../../assets/getting-started-first-steps-storage-folder.jpg)](https://docs.qdraw.nl/docs/getting-started/first-steps)

_[Read more in the First Steps](../first-steps.md)_

## Error case: To open Starsky, you need to install Rosetta. Do you want to install it now?

Rosetta is used to translate Intel instructions into Apple Silicon instructions.
You have probably downloaded the Intel-only build (`starsky-mac-x64-desktop.dmg`) on an Apple
Silicon Mac. Download the universal build instead:

- `starsky-mac-universal-desktop.dmg` - works on Apple Silicon and Intel Macs

The message looks like this:

![rosetta](../../assets/getting-started-desktop-desktop-macos-rosetta.jpg)



