---
sidebar_position: 18
title: "How RAW Files Work and How Thumbnails Are Made"
sidebar_label: "How RAW files work"
description: "What a RAW photo file contains and how Starsky makes thumbnails from it: embedded preview extraction or decoding the sensor data."
---


# How RAW files work

This page explains what a RAW file contains and the two ways Starsky makes a thumbnail from it:
reading the embedded preview, or decoding the sensor data. For the preview extraction in detail
see [RAW Embedded Preview Extraction](raw-embedded-preview-extraction.md).

## What a RAW file is

A RAW file is the sensor data of the camera with the settings needed to develop it, not a
picture yet. Almost all formats are a TIFF file (or a TIFF in another wrapper):

- **IFD0** holds the camera `Make` and `Model`, orientation, and often a small preview.
- **SubIFDs** hold the full size preview JPEG and the raw image itself, with width, height,
  bits per sample, compression and where the strips or tiles are.
- **Exif IFD and MakerNote** hold exposure data and manufacturer specific settings: white
  balance, black level, crop, compression tables. The MakerNote is a TIFF of its own, so its
  offsets are relative to its own header.
- Wrappers: Fujifilm RAF has its own big endian header that points to a JPEG and a TIFF-like block;
  Canon CR3 is an ISO box file (like HEIC) with the preview in a box; Sigma X3F and Fujifilm FFF are
  their own containers.

The sensor has one colour per photosite (a colour filter array, usually a Bayer pattern
RGGB; Fujifilm X-Trans uses a 6x6 pattern). That grid of single colour values is the **mosaic**.

## Way 1: the embedded preview

Every camera also writes a JPEG next to the raw data. Reading it is fast and matches what the
camera showed, so it is the first choice. The extractor walks the TIFF structure (or the CR3
boxes) to find JPEGs and reads the JPEG markers to see how each one is encoded, instead of
trusting the file name or tag. Only encodings it can use are accepted, and the others are skipped.
Which encodings, the edge cases and the per manufacturer quirks are in the preview page.

## Way 2: decode the sensor data

When there is no usable preview and `RawDecodeThumbnail` is on (the
default), `starsky.foundation.rawdecode` develops the raw data itself, without native libraries.

```
bytes -> decoder for the format -> RawImage (mosaic, black/white level, white balance, matrix)
      -> black level, white balance -> demosaic -> colour matrix -> tone curve -> crop and orient
      -> 8 bit sRGB
```

1. **Decode** the compressed mosaic. Each family stores the numbers differently:

   | Format | How the samples are stored |
   |---|---|
   | DNG | uncompressed, lossless JPEG, deflate, lossy JPEG, floating point; carries its own colour matrix |
   | Canon CR2 | lossless JPEG in slices (the sensor columns are interleaved in slices); sRAW is subsampled YCbCr |
   | Sony ARW | ARW1 and ARW2 difference coding, optionally encrypted, tiled lossless |
   | Nikon NEF | differences between neighbours with Huffman tables from the MakerNote, optional linearisation curve |
   | Panasonic RW2 | bit packed pixel groups or 16 byte blocks, black levels per channel in tags |
   | Olympus ORF | 16 bit words or a prefix code with constants in the MakerNote |
   | Pentax PEF | packed 12 bit or a Huffman table from the MakerNote |
   | Fujifilm RAF | uncompressed Bayer or X-Trans, or lossless compressed X-Trans |

2. **Black level and white balance**: subtract the sensor's black level, scale to the white
   level, multiply the channels by the as-shot white balance (from the file; if there is none, a
   grey-world estimate).
3. **Demosaic**: interpolate the two missing colours at every pixel. Starsky uses bilinear
   interpolation, fast and without artefacts but softer than dedicated algorithms.
4. **Colour matrix**: convert camera RGB to sRGB. DNG files contain this matrix. Other formats
   have none, so the matrix per camera model comes from `CameraProfiles`, fitted against macOS
   renderings of sample files (see below).
5. **Tone curve and gamma**: lift the midtones the way RAW viewers do, then apply the sRGB gamma.
6. **Crop and orient** with the camera's active area and the orientation tag.

### Why camera profiles are fitted

A colour matrix describes the filters of one sensor, and only DNG stores it. For the other
formats Starsky has a table per model with a fallback per brand. These are not measured camera
profiles, they reproduce the look of the macOS preview. A camera that is not in the table uses
the brand matrix, so colours can be a bit off. How to add one is in the readme of
`starsky.foundation.rawdecode`.

### Safety

Sizes in a RAW file are untrusted. Dimensions are limited (134 megapixels) and checked against the
file length before anything is allocated. Unsupported or damaged files throw
`NotSupportedException` or `InvalidDataException`, so the next generator in the chain is tried.
Decodes also run under a time limit so one hostile file cannot block the queue.

## The order Starsky uses

For RAW files the generators are tried in this order, and the first success wins:

1. embedded preview extraction
2. the operating system preview (macOS and Windows)
3. sensor data decode (`RawDecodeThumbnail`)

So most files never need the slow decode. It matters for files without a usable preview, such as
some DNG files from phones and scanners.
