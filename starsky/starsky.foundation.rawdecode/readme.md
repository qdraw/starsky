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
| DNG (CFA) | uncompressed, lossless JPEG, deflate. Not: linear/ProRAW DNG, half-float DNG |
| CR2 | lossless JPEG with slices. Not: sRAW/mRAW (YCbCr) |
| ARW | ARW2, uncompressed, tiled lossless. Not: ARW1 (A100, A300, A330, A350) |
| NEF / NRW | uncompressed, packed 12 bit, Huffman lossy (type 1 and 2) and lossless, 12 and 14 bit. Not: High Efficiency (TicoRAW, e.g. Z6 III) |
| RAF | uncompressed Bayer (12 bit packed) and X-Trans (16 bit words), lossless compressed X-Trans. Not: lossy compressed, compressed Bayer, Super CCD (FinePix E900) |

Everything else ( RW2, ORF, PEF, CR3, CRW, X3F, ...) throws `NotSupportedException`.

## Adding a format

Implement the check and the decode (see `Decoders/`) and register it in `RawDecoder.Decoders`.
Return a `RawImage`; the rest of the pipeline is shared. Formats that carry no colour matrix
(CR2, ARW, NEF, RAF) need an entry in `Processing/CameraProfiles.cs`.

## Colour profiles and the tone curve

CR2, ARW, NEF and RAF have no embedded colour matrix. `CameraProfiles` holds a camera RGB to linear sRGB
matrix per model plus one per brand as fallback. These were **fitted against macOS QuickLook
renderings** of the sample files (luminance normalised, ridge regularised towards the brand
matrix, rows summing to one so white stays white). They reproduce that look; they are not
measured camera profiles. Models with a single sample photo are only as good as that photo's
colours. To add a camera: render with `useCameraProfiles: false`, fit a 3x3 against a reference
rendering of the same file, and add the row.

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
