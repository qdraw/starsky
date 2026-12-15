# Starsky Desktop — macOS

Native macOS desktop app wrapping the Starsky photo-management backend inside a WKWebView.  
See [SPEC.md](SPEC.md) for the full architecture specification.

---

## Getting Started (local development)

### Prerequisites

- macOS 13 or later
- Xcode 15 or later (`xcode-select -p` should point to `/Applications/Xcode.app/…`)
- [xcodegen](https://github.com/yonaskolb/XcodeGen) — generates the Xcode project from `project.yml`

```bash
brew install xcodegen
```

### First-time setup

```bash
# From the repo root
cd mac
xcodegen generate        # creates starsky.xcodeproj
open starsky.xcodeproj   # or double-click in Finder
```

Run `xcodegen generate` again any time you add or remove Swift source files, or after pulling changes that modify `project.yml`.

### Build & run from the command line

```bash
cd mac
xcodebuild build \
  -project starsky.xcodeproj \
  -scheme starsky \
  -configuration Debug \
  -destination 'platform=macOS' \
  CODE_SIGN_IDENTITY="" CODE_SIGNING_REQUIRED=NO CODE_SIGNING_ALLOWED=NO
```

### Run the tests

```bash
cd mac
xcodebuild test \
  -project starsky.xcodeproj \
  -scheme starskyTests \
  -destination 'platform=macOS' \
  CODE_SIGN_IDENTITY="" CODE_SIGNING_REQUIRED=NO CODE_SIGNING_ALLOWED=NO
```

Expected output: `** TEST SUCCEEDED **` (all tests passing).

### Bundled backend

The app looks for the Starsky ASP.NET Core binary at:

```
starsky.app/Contents/MacOS/runtime-starsky-osx-arm64/starsky   # Apple Silicon
starsky.app/Contents/MacOS/runtime-starsky-osx-x64/starsky     # Intel
```

These are copied at build time from `starsky/osx-arm64/` and `starsky/osx-x64/`. A build warning is emitted when they are missing; Local mode will not work without them.

---

## Versioning

The app uses two version fields, both kept in [`starsky/Info.plist`](starsky/Info.plist):

| Key | Example | Purpose |
|---|---|---|
| `CFBundleShortVersionString` | `0.9.0-beta.2` | Human-readable semver shown in the UI and in Sparkle's update dialog |
| `CFBundleVersion` | `90002` | Machine-readable integer used by Sparkle and the App Store for version comparison. Must be numeric-only per Apple's requirements. |

Both fields are updated automatically by `starsky-tools/build-tools/app-version-update.js`. Run it with the new semver as argument:

```bash
node starsky-tools/build-tools/app-version-update.js 0.9.0-beta.2
```

### CFBundleVersion formula

`CFBundleVersion` is derived from the semver string using:

```
major × 1 000 000 + minor × 10 000 + patch × 100 + preType × 30 + preNumber
```

Pre-release type slots — `preNumber` must be < 30:

| Pre-release type | preType |
|---|---|
| `alpha` | 0 |
| `beta` | 1 |
| `rc` | 2 |
| stable | 3 (preNumber = 9 → slot value 99) |

Stable releases always sort above any pre-release of the same version:

| Version | CFBundleVersion |
|---|---|
| `0.9.0-alpha.1` | `90001` |
| `0.9.0-alpha.2` | `90002` |
| `0.9.0-beta.1` | `90031` |
| `0.9.0-beta.2` | `90032` |
| `0.9.0-rc.1` | `90061` |
| `0.9.0` | `90099` |
| `0.9.1` | `90199` |
| `1.0.0-alpha.1` | `1000001` |
| `1.0.0-beta.1` | `1000031` |
| `1.0.0-rc.1` | `1000061` |
| `1.0.0` | `1000099` |

Sparkle compares the `CFBundleVersion` of the installed app against the `sparkle:version` attribute in the appcast to decide whether an update is available.

---

## Before Releasing

### 1. Generate a Sparkle EdDSA keypair

Sparkle 2 requires an EdDSA key to sign update packages. Do this **once** and store the private key securely (it never goes in the repo).

```bash
# Download the Sparkle release and extract generate_keys
curl -L https://github.com/sparkle-project/Sparkle/releases/latest/download/Sparkle-2.x.x.tar.xz | tar -xJ
./bin/generate_keys
```

The tool prints:

```
Private key saved to ~/Library/Preferences/Sparkle/Sparkle_private_key
Public key (add to Info.plist): <base64-string>
```

In [`project.yml`](project.yml) set the build setting `SPARKLE_PUBLIC_ED_KEY` to your public key
(`Info.plist` reads it as `$(SPARKLE_PUBLIC_ED_KEY)`):

```yaml
SPARKLE_PUBLIC_ED_KEY: "PASTE_PUBLIC_KEY_HERE"
```

### 2. Set your Apple Developer Team ID

In [`project.yml`](project.yml), `DEVELOPMENT_TEAM` for the app target is set to the maintainer's
team ID (`LHZ4426ABB`). If you build and sign with your own Apple Developer account, replace it with
your 10-character Team ID. The `Debug` configuration leaves it empty and signs ad hoc (`-`).

```yaml
DEVELOPMENT_TEAM: "XXXXXXXXXX"   # your 10-character Team ID
```

Also fill in the `teamID` field in [`ExportOptions.plist`](ExportOptions.plist):

```xml
<key>teamID</key>
<string>XXXXXXXXXX</string>
```

### 3. Install the Developer ID certificate

Ensure "Developer ID Application: \<your name\> (\<team-id\>)" is installed in Keychain Access.  
Download it from [developer.apple.com/account → Certificates](https://developer.apple.com/account/resources/certificates/list) if needed.

### 4. Set up GitHub secrets for CI

Go to **Settings → Secrets and variables → Actions** in your GitHub repo and add:

| Secret name | Value |
|---|---|
| `STARSKY_APPLE_ID` | Your Apple ID email (e.g. `you@example.com`) |
| `STARSKY_APPLE_TEAM_ID` | Your 10-character Team ID |
| `STARSKY_NOTARYTOOL_APP_PASSWORD` | An app-specific password from [appleid.apple.com](https://appleid.apple.com) → App-Specific Passwords |
| `STARSKY_MACOS_CERTIFICATE` | Base64-encoded Developer ID Application `.p12`: `base64 -i cert.p12 \| pbcopy` |
| `STARSKY_MACOS_CERTIFICATE_PWD` | Password that protects the `.p12` file |
| `STARSKY_MACOS_KEYCHAIN_PASSWORD` | Any strong random string — used only for the throwaway CI keychain |

#### Verifying CI signing

Watch the `build_mac_native`, `build_mac_arm64`, and `build_mac_x64` jobs after pushing a tag.

- **Archive step** — if the keychain import worked, `xcodebuild archive` completes without "No signing certificate found." A failure here means `STARSKY_MACOS_CERTIFICATE` or `STARSKY_MACOS_CERTIFICATE_PWD` is wrong.
- **Notarize step** — signing and notarizing are independent; a passing archive does not guarantee notarization succeeds. If notarization fails, check `STARSKY_APPLE_ID`, `STARSKY_APPLE_TEAM_ID`, and `STARSKY_NOTARYTOOL_APP_PASSWORD`.

### 5. Create the Sparkle appcast

After your first signed build, generate an appcast XML file and host it at the `SUFeedURL` configured in [`starsky/Info.plist`](starsky/Info.plist):

```
https://qdraw.nl/special/starsky/appcast-macos/
```

Use `sparkle-generate-appcast` (included in the Sparkle distribution):

```bash
./bin/generate_appcast /path/to/release/folder/
```

Upload the resulting `appcast.xml` to your web server at the URL above.

### 6. Release build (manual)

```bash
cd mac
xcodegen generate

# Archive
xcodebuild archive \
  -project starsky.xcodeproj \
  -scheme starsky \
  -configuration Release \
  -archivePath ../build/starsky.xcarchive \
  ARCHS="arm64 x86_64"

# Export signed app
xcodebuild -exportArchive \
  -archivePath ../build/starsky.xcarchive \
  -exportPath ../build/ \
  -exportOptionsPlist ExportOptions.plist

# Create DMG
brew install create-dmg
create-dmg \
  --volname "Starsky" \
  --window-size 600 400 \
  --icon-size 100 \
  --icon "starsky.app" 175 190 \
  --app-drop-link 425 190 \
  ../build/starsky.dmg \
  "../build/starsky.app"

# Notarize
xcrun notarytool submit ../build/starsky.dmg \
  --apple-id "$APPLE_ID" \
  --team-id "$APPLE_TEAM_ID" \
  --password "$NOTARYTOOL_APP_PASSWORD" \
  --wait

# Staple
xcrun stapler staple ../build/starsky.dmg

# Verify
spctl -a -vvv ../build/starsky.app
```

Release builds on tagged commits are automated via [`.github/workflows/desktop-macos-pr-build.yml`](https://github.com/qdraw/starsky/actions/workflows/desktop-macos-pr-build.yml).

---

## Project structure

```
mac/
├── SPEC.md                    full architecture specification
├── README.md                  this file
├── project.yml                xcodegen spec (source of truth for the Xcode project)
├── ExportOptions.plist        Developer ID export settings for notarization
├── starsky/
│   ├── App/
│   │   ├── main.swift                  entry point
│   │   ├── AppDelegate.swift           thin NSApplicationDelegate adapter / menu bar
│   │   ├── AppCore.swift               startup, shutdown and coordination logic (testable)
│   │   └── ApplicationInfo.swift       version string from bundle
│   ├── Models/                        Codable data types
│   ├── Presentation/                  presenters and window manager protocol
│   ├── Services/
│   │   ├── ApplicationPaths.swift      app data / log / temp locations
│   │   ├── BackendService.swift        manages the bundled ASP.NET Core process
│   │   ├── DailyFileLogger.swift       daily log files
│   │   ├── DownloadCoordinator.swift   WKDownload delegate per window
│   │   ├── FileDownloadService.swift   downloads files for remote editing
│   │   ├── FileWatcherService.swift    watches settings.json for live changes
│   │   ├── LanguageService.swift       resolves the language handed to the web UI
│   │   ├── MountWatcherService.swift   shells out to starskymountwatchercli
│   │   ├── MountWatcherServiceProtocol.swift  protocol + MountWatcherStatus enum
│   │   ├── NavigationService.swift     navigation decisions for the web view
│   │   ├── PortFinder.swift            finds a free TCP port
│   │   ├── RemoteUrlValidator.swift    validates the remote-mode URL
│   │   ├── RoutePersistenceService.swift  remembers the last route
│   │   ├── SettingsService.swift       reads/writes DesktopSettings
│   │   └── UpdateService.swift         Sparkle auto-update wrapper
│   ├── Windows/                       NSWindowController subclasses + WKWebView
│   ├── WindowManager.swift            manages open MainWindowController instances
│   └── Resources/Assets.xcassets     AppIcon (populate before release)
└── starskyTests/
    ├── Helpers/FakeURLProtocol.swift  offline HTTP testing
    ├── FakeCreateAn/
    │   ├── CreateFakeStarskyBin/      fake ASP.NET Core binary for BackendService tests
    │   └── CreateFakeProcessBin/      fake shell scripts for MountWatcherService tests
    ├── Models/                        model tests
    └── Services/                      service tests
```

---

## MountWatcher

The macOS desktop app can manage [MountWatcher](../../features/import/mountwatchercli.md) — a background service that auto-imports photos when a camera card is connected.

### Enabling from the menu

Open the Starsky menu bar icon → **MountWatcher** → **Enable MountWatcher**.

The submenu refreshes each time it opens and shows:

| Service state | Menu shows |
|---|---|
| Disabled | "Enable MountWatcher" |
| Enabled, running | "Status: Running" + "Disable MountWatcher" |
| Enabled, stopped | "Status: Not Running" + "Disable MountWatcher" |

### How it works

- The app shells out to `starskymountwatchercli --install` / `--uninstall` (bundled in the runtime directory) for service management. No launchd logic is duplicated in Swift.
- The enabled/disabled preference is stored in `DesktopSettings` (`~/Library/Application Support/starsky/settings.json`), so it survives restarts and Sparkle updates.
- On startup the app re-enables MountWatcher if the preference is set. If enabling fails, the preference is cleared and an error is shown.
- Before Sparkle installs an update, `stopSync()` is called so the launchd agent is unloaded before the bundle is replaced. The next launch re-enables it automatically.

### Requirement

`starskymountwatchercli` must be present in the app bundle at:

```
starsky.app/Contents/MacOS/runtime-starsky-osx-arm64/starskymountwatchercli   # Apple Silicon
starsky.app/Contents/MacOS/runtime-starsky-osx-x64/starskymountwatchercli     # Intel
```

It is included automatically in release builds alongside the `starsky` backend binary.
