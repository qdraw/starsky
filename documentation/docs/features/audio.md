---
description: "Starsky indexes audio files next to your photos and videos, such as voice memos, with thumbnails and playback in the browser."
title: "Audio File Support in Starsky"
sidebar_label: "Audio Support"
---

# Audio Support

Starsky indexes audio files next to your photos and videos, for example voice memos or recorded
sound. Audio files get a thumbnail in the folder view and an audio player in the detail view.

## Supported formats

| Extension | Container | Detected by |
|---|---|---|
| `.m4a` | MPEG-4 audio (AAC, Apple Lossless) | the `ftyp M4A` header |
| `.mp3` | MPEG layer 3 | an `ID3` tag, or an MPEG frame sync at the start of the file |
| `.aac` | raw AAC stream (ADTS), not the MP4 container | an ADTS frame sync at the start of the file |
| `.wav` | RIFF WAVE (usually uncompressed PCM) | the `RIFF` ... `WAVE` header |

Other audio formats (`.flac`, `.ogg`, ...) are not supported yet.

All types are picked up by [synchronization](synchronization.md) and by import, like any other
supported file. Metadata (for example tags and description) is read and written with ExifTool.

## Thumbnails

The thumbnail is created with FFmpeg and tries two sources, in this order:

1. **Cover art**: the picture embedded in the file (the `covr` atom in `.m4a`, the attached
   picture in the `ID3` tag of an `.mp3`).
2. **Waveform**: when there is no cover art, for example with a voice memo, a 3:2 landscape
   image of the audio waveform is rendered. Raw `.aac` and `.wav` files cannot hold cover art,
   so they always get the waveform.

FFmpeg is downloaded automatically when it is not installed, the same as for
[video thumbnails](video.md). Until the thumbnail is generated a file-type icon is shown.

## Playback

Open an audio file in the detail view to play it with the built-in audio player. Whether the file
can be played depends on the codecs your browser supports.

## Stacks

Files with the same name in the same folder are a [stack](stacks.md). When `song.m4a` and
`song.mp3` are in the same folder, only one of them is shown in the folder view. Give files
a different name, or turn stacks off, to see both.

## Related features

- [Files and folders](files-and-folders.md): where audio files live
- [Metadata](metadata.md): tags for audio files
- [Video support](video.md): video playback and thumbnails
