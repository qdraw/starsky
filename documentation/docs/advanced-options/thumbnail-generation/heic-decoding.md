---
sidebar_position: 16
title: "HEIC Thumbnails on Linux, Docker, macOS and Windows"
sidebar_label: "HEIC thumbnails without an operating system decoder"
description: "Create thumbnails for HEIC and HEIF photos from iPhone and Android on Linux, Docker, macOS and Windows with Starsky's built-in decoder."
---


# HEIC thumbnails without an operating system decoder

HEIC and HEIF photos (iPhone, many Android phones) need a decoder to make thumbnails.
Starsky tries these, in order:

1. The operating system preview (macOS and Windows). It is fast and colour managed.
2. A built-in decoder written in C# (`starsky.foundation.heifdecode`). It works everywhere,
   including Linux and Docker, where there is no system decoder.

The built-in decoder is only used when the first one fails, so on macOS and Windows nothing changes.

## Setting

`HeifDecodeThumbnail` - default `true`. Set it to `false` to never use the built-in decoder
(see the app settings list in the Starsky readme).

```bash
app__HeifDecodeThumbnail=false
```

## What is supported

| Supported | Not supported (no thumbnail from this decoder) |
|---|---|
| Single images and tile grids (iPhone) | Overlay images (`iovl`) |
| 8 and 10 bit, 4:2:0, 4:2:2 (macOS screenshots) and black and white | 4:4:4, more than 10 bit |
| Rotation, mirror and crop, alpha | HEIC image sequences (inter-coded frames) |
| Several HEIC variants from iPhone and Android | Gain maps and depth maps (ignored) |

A file that is not supported or is damaged does not stop the import: the thumbnail is skipped
and the other files continue. The colours follow the profile in the file (BT.709 for most
phones); no ICC conversion is done, so a wide colour (Display P3) photo can look slightly less
saturated than in a colour managed viewer.

## Performance

The decoder is slower than a native one: a 12 megapixel iPhone photo takes about 0.7 seconds on a
12 core machine. A decode uses all cores and several full-size buffers, so a bulk import
runs at most `ProcessorCount / 4` HEIC decodes at the same time. Memory use is the main thing to
watch with large photos on a small container.

For what is inside a HEIC file and how it becomes pixels, see [How a HEIC file works](heic-format.md). For
why the decoder was written this way, see the readme of `starsky.foundation.heifdecode`.
