---
sidebar_position: 17
description: "What is inside a HEIC/HEIF photo file and how Starsky decodes the container, tiles and metadata into pixels for thumbnails."
---


# How a HEIC file works

This page explains what is inside a HEIC/HEIF photo and how Starsky turns it into pixels. For
the setting and the supported features see [HEIC thumbnails](heic-decoding.md).

## A container with items

A `.heic` file is not an image stream, it is a box structure (ISO base media file format, the
same family as `.mp4`). Boxes are `size, type, payload` and nest. The important ones:

| Box | What it holds |
|---|---|
| `ftyp` | File brand (`heic`, `mif1`), tells readers what to expect |
| `meta` | Everything that describes the content, with the boxes below |
| `pitm` | Which item is the primary image |
| `iinf` / `infe` | The list of items and the type of each: `hvc1` (HEVC picture), `grid`, `iovl` (overlay), `Exif`, `mime` (XMP) |
| `iloc` | Where the bytes of each item are: in the file, in the `idat` box, or inside another item; one or more extents |
| `iref` | Relations between items: `dimg` (a grid is made of these tiles), `thmb` (thumbnail), `auxl` (auxiliary image), `cdsc` (Exif describes the image) |
| `iprp` / `ipco` / `ipma` | Properties and which items have them |
| `mdat` | The payload |

Properties that matter for the picture:

- `ispe` - image width and height as coded
- `hvcC` - HEVC configuration: bit depth, chroma format and the parameter sets (VPS, SPS, PPS)
- `colr` - colour: `nclx` (primaries, transfer, matrix, full range) or an ICC profile
- `irot` / `imir` - rotation in quarter turns, mirror
- `clap` - clean aperture: the crop to show
- `auxC` - marks an auxiliary image, such as an alpha plane (`urn:mpeg:mpegB:cicp:systems:auxiliary:alpha`)

## The primary image is often a grid

Phone cameras do not code one 12 megapixel picture. An iPhone photo is a `grid` item that says
"4 rows, 6 columns, 4032x3024" and points to 24 `hvc1` tiles of 512x512 with `dimg`
references. Tiles are independent, which is why decoding them in parallel is the big
performance win. The right and bottom tiles can extend beyond the grid size; the extra part is
cut off. The file also holds a small thumbnail item, often a gain map (a grey auxiliary image
for HDR) and an `Exif` item.

## The pixels: HEVC intra pictures

Each `hvc1` item is one HEVC picture with only intra prediction (an I-frame), stored without
start codes: every NAL unit has a length prefix. Decoding follows H.265:

1. **Parameter sets** (SPS, PPS) and the slice header give sizes, bit depth, chroma format,
   tiles, scaling lists and quantisation settings.
2. **CABAC** decodes the entropy coded slice data into a coding quadtree: coding tree units
   (16, 32 or 64 pixels) split into coding units, then transform units.
3. **Prediction**: every block is predicted from its already decoded neighbours (planar, DC or
   one of 33 angles).
4. **Residual**: coefficients are scaled by the quantiser, inverse transformed (DCT or DST,
   transform skip, or lossless bypass) and added to the prediction.
5. **Loop filters**: deblocking smooths block edges, sample adaptive offset (SAO) corrects
   banding and ringing.

The result is three planes (Y, Cb, Cr). Chroma is usually half the size in both directions
(4:2:0); macOS screenshots use 4:2:2 (half the width only); a gain map is 4:0:0 (luma only).

## From planes to the picture you see

1. Tiles are placed into one YCbCr canvas, the crop of the stream (SPS conformance window) is applied.
2. Chroma is upsampled and YCbCr becomes RGB with the matrix from `colr`/`nclx` or the stream
   (BT.709 for most phones, full or limited range).
3. `clap` crops, then `irot` and `imir` turn and mirror, in the order the file lists them.
4. If the file has no `irot`/`imir` but its Exif orientation says it is rotated, the Exif
   orientation is used, so the thumbnail is upright like the other formats in Starsky.
5. The alpha plane, when present, goes through the same crop and rotation.

What is not done: ICC conversion to sRGB, HDR gain map tone mapping, overlays (`iovl`), inter
prediction (HEIC sequences) and bit depths above 10.

Where this lives in the code: `starsky.foundation.heifdecode` (readme there for the design
choices and how it is tested), used by `HeifDecodeThumbnailGenerator`.
