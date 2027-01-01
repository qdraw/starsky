---
slug: starsky-2026-year-in-review
title: "Starsky 2026 Year in Review – Native Apps, Safer Defaults, and a Growing Media Library"
description: "Starsky in 2026: native desktop apps, safer defaults and a growing media library, from version 0.7.6 to 0.9.10."
authors: dion
tags: [photo management, software update]
date: 2026-12-13
image: https://media.qdraw.nl/log/de-7-dingen-die-ik-miste-bij-het-beheren-van-mijn-foto-collectie/1000/02_starsky_v052_kl1k.jpg
---

# Starsky 2026 Year in Review – Native Apps, Safer Defaults, and a Growing Media Library

If 2025 was the year of maturity, **2026 was the year Starsky started to feel like a product**. We went from **0.7.6 to 0.9.10** (with 0.9.11 on the way), shipped nearly 40 version entries (betas included), replaced both desktop apps, moved to .NET 10, and spent a serious amount of time on security and on the photo workflow itself: importing, renaming, fixing timezones, and publishing.

{/* truncate */}

## January: Getting Photos In and Sorted

The year opened with features that make the first and last steps of a workflow easier.

- **Cloud Import (0.7.6)**: import files directly from a cloud provider, starting with Dropbox, with scheduling (for example every hour or every 10 minutes).
- **Batch rename by date and time (0.7.7)**: a long-requested feature that renames a whole selection in one go.
- **Timezone shifting (0.7.8–0.7.10)**: camera clock set wrong, or photos taken after a flight? You can now correct a custom offset or use the EXIF timezone, preview the result, and repair filenames afterwards. This needed a seeded GeoNames city database and daylight-saving aware detection, so it grew into one of the bigger features of the year.
- **Breaking change**: the hashes for `mp4` files changed to avoid video duplicates.

## February and March: Everyday Quality of Life

- **Search** got `-artist`, `-lensmodel` and `-makecameraserial`, plus an IPTC Artist field.
- **Preferences** were split into tabs, with a section for cloud sync.
- **Publishing** grew up: image optimization with `MozJPEG`, and uploading the generated ZIP to an FTP server. As part of this the `WebFtp` field became `PublishProfilesRemote` (a breaking change).
- A city search in the geo modal, and a right-click menu on the map to copy street names.

## April and May: RAW, Mounts and Queues

- **RAW previews**: embedded JPEG previews are extracted from CR3, TIFF-based RAW, FFF and X3F files, so RAW photos finally get a usable thumbnail without a full decode. Canon CR2 support for older EOS bodies followed in May.
- **`starskyMountWatcherCli`**: plug in a memory card and Starsky imports it automatically. Includes a timestamped backup copy and an optional "delete after import".
- **Flexible background queue**: in-memory, database or RabbitMQ backends, so heavy work no longer has to live inside the web process.
- **Custom AI tags**: `SuggestedTags` and `RejectedTags` fields for AI-generated suggestions.
- And one lesson: **0.7.17 had a MySQL migration problem** and was marked "skip". Fixed in 0.7.18, and a reminder that migrations deserve extra care.

## August and September: The Big Shift

Summer was quiet on features and busy under the hood.

- **.NET 8 to .NET 10** (0.8.0): the whole stack moved to the new runtime.
- **Docker** now runs with a fixed UID/GID 1000, which makes file ownership predictable.
- **Native desktop apps (0.9.0)**: the Electron apps were replaced by a **Swift/AppKit app on macOS** and a **WPF app on Windows**. Both are thin shells around the same backend and web UI, support Sparkle/pre-release update channels, and can install the MountWatcher from a menu. Windows users needed to uninstall versions below 0.8.2 first.
- The macOS app later got a language switcher (English, Nederlands) and a dynamic Dock menu.
- Along the way: keyboard navigation (next/previous) and drag-and-drop in the archive, and fixes for a macOS CoreGraphics memory leak and WebSocket/disk watcher memory.

For more detail, see the [0.9.0 release post](/blog/whats-new-in-starsky-v090).

## October and November: Security Hardening

A large part of the autumn went to making Starsky safer to put on the internet.

- **Rate limiting** per client IP on endpoints that work without a login.
- **SSRF and zip-bomb protection** for import-from-URL and unzip.
- **Path traversal guards**: `..` cannot leave the storage folder.
- **Login hardening**: deleted accounts can no longer use their cookie, and password checks take constant time.
- **Trusted proxies**: `X-Forwarded-For` is no longer blindly trusted (important for the rate limiter and `NoAccountLocalhost`). Use `app__TrustedProxies` or `app__TrustedProxiesCloudflare`.
- **Optional encryption of the data protection keys** with a certificate.
- **SixLabors.ImageSharp removed** in favour of SkiaSharp, due to known vulnerabilities and licensing.
- **Opt-out crash reports (Sentry)**, without personal data. See the telemetry docs. Disable with `app__EnableCrashReports=false`.
- `linux-arm` (32 bit) was dropped; use `linux-arm64`.

## December: Beyond Photos

The last month broadened what Starsky understands:

- **Audio files**: `.m4a`, `.mp3`, `.aac` and `.wav` with an audio player and thumbnails (embedded cover art, or a generated waveform).
- **GPX thumbnails**: a small map-style image of your track, optionally drawn on OpenStreetMap tiles. This can be switched off with `app__GpxThumbnailOpenStreetMap=false`.
- **HEIC thumbnails everywhere**: a new managed HEIF decoder means HEIC photos get thumbnails on Linux and Docker too, without native dependencies.
- **Swagger replaced by Scalar** (a breaking change): the UI moved to `/scalar` and the OpenAPI document to `/openapi/starsky.json`.
- Very large panoramas no longer fail thumbnail generation.

## By the Numbers

- **38 version entries** (betas included), from 0.7.6 to 0.9.10
- **900+ commits** in 2026, together with a steady stream of dependency updates
- **2 new native desktop apps**, **1 new runtime** (.NET 10), **1 new CLI** (MountWatcher)
- **5 breaking changes** documented in the changelog

## What I Learned

1. **Native shells beat Electron for this app.** The backend does the work, so the shell should stay small.
2. **Security work never feels finished**, but doing it in one focused sweep was far better than patching piecemeal.
3. **Small formats add up.** RAW previews, HEIC, audio and GPX each look minor, but together they make "my whole collection in one place" real.
4. **Skipping a release is fine.** Marking 0.7.17 as "skip" was better than pretending it worked.

## Looking Ahead to 2027

The plan is to keep the foundation steady while polishing the new desktop apps, extending the AI tag workflow, and filling the remaining format gaps. As always, issues and ideas are welcome on [GitHub](https://github.com/qdraw/starsky).

Thank you to everyone who filed issues, tested the betas, and kept the feedback coming. Here's to 2027.
