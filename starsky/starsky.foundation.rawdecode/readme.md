# starsky.foundation.rawdecode

Decodes the sensor data of RAW files in pure managed code: no NuGet packages, no native libraries,
and no use of the embedded JPEG preview (that is `starsky.foundation.thumbnailgeneration`).

```
bytes -> IRawDecoder (per format) -> RawImage (CFA mosaic + levels + white balance)
      -> RawRenderer: black level, white balance, demosaic, colour matrix, tone curve, crop, orient
      -> RgbImage (8 bit sRGB)
```

| Format | Status |
|---|---|
| DNG | CFA and linear (ProRAW, scanners): uncompressed, lossless JPEG, deflate, lossy JPEG, half, 24 and 32 bit float. Not: JPEG XL, OpcodeList gain maps |
| CR2 | lossless JPEG with slices, and sRAW/mRAW (subsampled YCbCr, converted to RGB the way the camera encodes it) |
| ARW | ARW1 (A100, A300, A330, A350), ARW2, uncompressed, tiled lossless |
| NEF / NRW | uncompressed, packed 12 bit, Huffman lossy (type 1 and 2) and lossless, 12 and 14 bit. Not: High Efficiency (TicoRAW, e.g. Z6 III) |
| RW2 | Panasonic RawFormat 2-4 (14 pixel bit groups) and 6 (16 byte blocks: S1R, GH5 II). Not: formats 5, 7, 8 (GH5S, pixel shift, GH6/S5 II tiled) |
| ORF | uncompressed 16 bit words (E-1) and the 12/14 bit prefix code (E-5xx, E-P, E-M). Not: packed 12 bit E-300/E-500 |
| PEF | packed 12 bit (*ist DL) and Pentax Huffman (K-3). Not: lossy |
| RAF | uncompressed Bayer (12 bit packed) and X-Trans (16 bit words), lossless compressed X-Trans. Not: lossy compressed, compressed Bayer, Super CCD (FinePix E900) |

Everything else (CR3, CRW, X3F, ...) throws `NotSupportedException`.

For an explanation of how RAW files are built and how this decoder is used, see
`starsky.foundation.thumbnailgeneration/raw-formats.md`.

## Adding a format

Implement the check and the decode (see `Decoders/`) and register it in `RawDecoder.Decoders`.
Return a `RawImage`; the rest of the pipeline is shared. Formats that carry no colour matrix
(CR2, ARW, NEF, RAF, RW2, ORF, PEF) need an entry in `Processing/CameraProfiles.cs`.

## Colour profiles and the tone curve

CR2, ARW, NEF, RAF, RW2, ORF and PEF have no embedded colour matrix. `CameraProfiles` holds a camera RGB to linear sRGB
matrix per model plus one per brand as fallback. These were **fitted against macOS QuickLook
renderings** of the sample files (luminance normalised, ridge regularised towards the brand
matrix, rows summing to one so white stays white). They reproduce that look; they are not
measured camera profiles. Models with a single sample photo are only as good as that photo's
colours. To add a camera: render with `useCameraProfiles: false`, fit a 3x3 against a reference
rendering of the same file, and add the row.

Models without a fitted row use `LibRawCameraProfiles` (generated, ~820 models) before the brand fallback.
It is converted from LibRaw's `src/tables/colordata.cpp` (LGPL 2.1 / CDDL, LibRaw LLC; the values come from
Adobe DNG Converter, dcraw and the LibRaw authors) by `starsky-tools/build-tools/libraw-camera-profiles.js
<path to LibRaw>`. Matching follows LibRaw: the first row of the brand whose prefix the model starts with. Only
the colour matrix is used; LibRaw's per model black and maximum are not.

`ToneCurve` is the pooled median input/output luminance relation to the same reference over
all sample cameras. QuickLook's per-file exposure varies by roughly +-40% around it.

Bayer phase of CR2 is not in the file: `CfaDetector` finds where green sits, and
`CameraProfiles.FindCfa` pins models where a strongly coloured scene fools the white balance check.

## Nikon NEF notes

Compressed NEF stores differences between neighbouring samples, Huffman coded with one of six
built-in tables (12/14 bit x lossy/lossless; lossy files switch table at a "split" row). The
table, predictors and the optional linearization curve come from MakerNote tag 0x96. The
MakerNote is a TIFF of its own, so its offsets count from its own header. Decoding is
bit-exact against LibRaw's unprocessed dump for every sample except the 14 bit *lossy* tree, for
which no sample file exists, so that table is untested.

Black level (tag 0x3d) is in 14 bit units and is shifted down for 12 bit files. Some bodies
crop the sensor margins; those sizes sit in `NefDecoder.Margins`. White balance is tag 0x0c.
The D50 stores it in an encrypted block (needs Nikon's key tables), so it uses a fixed default.

## Fujifilm RAF notes

The big endian RAF header locates a block whose first 2048 bytes are a little endian TIFF
(tag 0xf000) with width, height, bit depth, black level, white balance (green, red, blue gains)
and where the pixels start. The camera's own crop (header tags 0x110/0x111) removes the sensor
margins. Orientation is the only thing read from the preview JPEG's Exif block.

X-Trans is a 6x6 pattern, so the CFA pattern, crop, normalise and demosaic code works on a
period of 2 or 6. The stored X-Trans layout is rotated 180 degrees relative to the pixel data
(checked against per cell means of real files). Demosaic is plain bilinear with a wider search
window where a colour is missing, so X-Trans output is softer than a dedicated algorithm.
Decoding is bit-exact against LibRaw's unprocessed dump for the four uncompressed samples.

Compressed X-Trans (`Codecs/FujiCompressedDecoder.cs`) follows the format as documented in LibRaw's
`fuji_compressed.cpp` (LGPL 2.1 / CDDL; credit to its authors, Alexey Danilchenko and LibRaw LLC);
the code here is an independent C# implementation. It is bit-exact against LibRaw for the X-H2S
sample. The lossy variant and the compressed Bayer variant are spelled out in that source too but
are not implemented because there is no sample file to verify them with.

The CR2 Bayer phase is the one *after* cropping to the active area. A frame that is not RGGB with an
odd crop offset (PowerShot G10: GBRG frame, crop 20,17) can leave a phase the detector cannot
recover, so such bodies are pinned in `CameraProfiles.CfaPhases`. The G10 also stores its ColorData
as bytes and has its white balance and black level there (the masked strip measures wrongly).

## Panasonic, Olympus and Pentax notes

All three were checked bit-exact against LibRaw's `unprocessed_raw` mosaic dumps (reference only, never
a runtime dependency); the bit layouts follow LibRaw's decoders, credited to Dave Coffin and the LibRaw authors.

- RW2 is a TIFF with version number 0x55 and Panasonic specific IFD0 tags: sensor size (2, 3), active area
  borders (4-7), CFA (9: 1=RGGB 2=GRBG 3=GBRG 4=BGGR), per channel black (0x1c-0x1e, plus 15 for RawFormat 4),
  white balance (0x24-0x26) and RawFormat (0x2d). The camera's aspect-ratio crop (0x2f-0x32) is ignored so
  a 1:1 shot keeps the full sensor, like macOS QuickLook and LibRaw.
- RawFormat 2-4 read backwards through 0x4000 byte pages that start at a rotation of 0x2008, which is why
  `LegacyBitReader` looks odd. RawFormat 6 rows are independent, so they decode in parallel.
- ORF stores the coding constants of the compressed variant in the MakerNote ImageProcessing block (tags
  0x640-0x653, hexadecimal ids). Crop, black, white balance and valid bits come from the same block (E-1: the
  older main MakerNote tags). Two MakerNote layouts exist: `OLYMP\0` (offsets from the file) and `OLYMPUS\0II`
  (offsets from the note).
- PEF compressed data is described by a Huffman table in MakerNote tag 0x220. The K-3 has no crop tags;
  a four pixel shielded border on left and right is removed by model.
- `CameraProfiles.Key` strips company suffixes ("IMAGING CORP.", "CORPORATION") so all makes of a brand
  share one profile; Ricoh-made Pentax files are reported as PENTAX.
