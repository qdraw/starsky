---
description: "iOS Live Photos in Starsky: a still and its short .mov are paired and the clip plays in the detail view, once (Live) or on repeat (Loop)."
title: "Live Photos: Play the Video Behind an iPhone Photo"
sidebar_label: "Live Photos"
---

# Live Photos

An iPhone saves a Live Photo as two files: a still (`IMG_1234.HEIC`) and a short video
(`IMG_1234.MOV`). Starsky pairs them and plays the clip in the detail view, so you do not have to
open the `.mov` as a separate item.

## Which files are a Live Photo

A pair is detected when, in the same folder:

- exactly **one still** with the extension `.heic`, `.heif`, `.jpg` or `.jpeg`, and
- exactly **one `.mov`**

share the same filename stem (everything before the extension).

```
/2026/IMG_1234.HEIC   ─┐  Live Photo
/2026/IMG_1234.MOV    ─┘

/2026/IMG_1235.HEIC   ─┐
/2026/IMG_1235.JPG    ─┤  not a Live Photo: two stills, so it is unclear which one belongs to the video
/2026/IMG_1235.MOV    ─┘

/2026/IMG_1236.JPG   ─┐  not a Live Photo: an `.mp4` is a normal video, see Stacks
/2026/IMG_1236.MP4   ─┘
```

:::note

The pair is matched on the file name only. The Apple `ContentIdentifier` and the length of the clip
are not read, so an unrelated `.mov` that has the same name as a photo is paired as well.

:::

The pair is worked out when a photo is opened, from the files that are already in the folder. Nothing
extra is stored in the database, so there is no migration and no rescan needed for existing photos.

The two files are still a [stack](stacks.md): the folder view shows one thumbnail, and rename,
metadata changes and trash keep both files together.

## Play the video

Open the photo in the detail view. A **Live Photo** badge is shown in the top left corner.

- Hover the badge (or touch it, or move to it with the <kbd>Tab</kbd> key) to play the clip over the
  photo. The still is shown again when you leave the badge.
- The clip is preloaded in the background when the photo opens, so it starts without waiting for the
  download. Photos in the folder view do not load the clip.
- The clip is muted.

### Live and Loop

Click the badge to choose how the clip plays, the same two options as on iOS:

| Option | Behaviour |
|---|---|
| **Live** | Plays the clip once while the badge is hovered, touched or focused (default) |
| **Loop** (_Herhaal_) | Repeats the clip continuously, without hovering. It keeps repeating on the next photos and after a reload |

The selected option has a checkmark. Press <kbd>Escape</kbd> or choose **Live** in the menu to stop
looping. <kbd>Escape</kbd> also closes the menu and leaves the detail view.

The choice is saved in the browser (`localStorage`, key `livePhotoMode`), so it is not shared between
browsers or devices.

## API

The detail view response of `GET /api/index?f=/path/IMG_1234.HEIC` contains the path of the video
when the photo is a Live Photo:

```json
{
  "fileIndexItem": { "filePath": "/2026/IMG_1234.HEIC" },
  "livePhotoVideoPath": "/2026/IMG_1234.MOV"
}
```

The field is not present when the photo is not a Live Photo. The video itself is available with
`GET /api/download-photo?f=/2026/IMG_1234.MOV&isThumbnail=false`.

## Limitations

- **Browser support**: the clip is played by the browser. An iPhone records HEVC (H.265), which
  some browsers cannot play. In that case the photo stays visible and nothing happens.
- **Android Motion Photos** are not supported. They store the video _inside_ the JPEG and not as a
  second file.
- Edited Live Photos in which the video has another name than the still are not paired.

## Related features

- [Stacks](stacks.md): how files with the same name are grouped
- [Video support](video.md): playback and thumbnails of video files
- [HEIC format](../advanced-options/thumbnail-generation/heic-format.md): thumbnails of `.heic` files
