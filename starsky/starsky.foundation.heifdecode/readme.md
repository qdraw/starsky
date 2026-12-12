# starsky.foundation.heifdecode

A pure managed HEIC/HEIF decoder: an ISOBMFF/HEIF container reader, an HEVC intra-picture
decoder and a YCbCr to RGB converter. No NuGet packages and no native libraries.

## Why this exists

HEIC thumbnails normally come from the operating system (`NativePreviewThumbnailGenerator`:
macOS and Windows). On Linux and in Docker there is no such decoder, so HEIC photos from phones
got no thumbnail. LibRaw, which the RAW decoders were modelled on, has no HEIC decoder to port.

Options that were considered:

| Option | Why not |
|---|---|
| Native libheif/libde265 | A native dependency per platform and architecture; breaks the rule that all logic lives in the backend without native dependencies (see `starsky.foundation.rawdecode`) |
| Shelling out to ffmpeg or ImageMagick | Needs the tool installed; ffmpeg also mishandles iPhone grid images (see Verification) |
| A NuGet package | CLAUDE.md asks to avoid new dependencies; most packages wrap native code |
| **Write the decoder from the H.265 spec** | Chosen: a still HEIC is only the intra subset of HEVC, which is a bounded amount of work |

Because the native generator is faster and colour managed, it stays first in line. This decoder
is the fallback behind it (see `HeifDecodeThumbnailGenerator` and the `HeifDecodeThumbnail`
setting, on by default).

## Scope

Still pictures only: intra slices, 8 and 10 bit, 4:2:0, 4:2:2 and 4:0:0. This covers what iPhones,
Android phones and macOS screenshots write. Anything else throws `NotSupportedException` (inter
prediction, 4:4:4, more than 10 bit, PCM, `transform_skip_context`, `persistent_rice_adaptation`, `iovl`
overlays); corrupt input throws `InvalidDataException`. A caller, such as the composite
thumbnail generator, treats both as "try the next source". The decoder never returns a wrong
picture silently for a stream it does not understand.

Not done on purpose: ICC to sRGB conversion (the profile is returned in `HeifImage.IccProfile`),
HDR gain map tone mapping, depth maps, Exif and writing HEIC.

## How it is built

```
Container/   boxes, items, iloc, iref, properties, grid/overlay tree     HeifContainer
Hevc/        NAL, parameter sets, slice header                           Sps, Pps, SliceHeader
             CABAC and syntax parsing                                    SliceDataParser
             intra prediction, scaling, transforms, QP                   HevcReconstructor
             deblocking and SAO                                          LoopFilter
Color/       YCbCr to RGB, grid stitching, clap/irot/imir                ColourConverter, YuvImage
HeifDecoder  public facade: Decode(byte[]) -> HeifImage
```

Choices and the reasons behind them:

- **Parse and reconstruct are separate.** `SliceDataParser` only produces syntax (an
  `Action<CtuSyntax>` callback receives each CTU); `HevcReconstructor` turns it into samples. The
  parser can then be checked on its own (every real tile must end exactly on its stop bit), and
  reconstruction can be compared bit for bit without the loop filters.
- **Grids are decoded tile by tile, in parallel, and stitched before colour conversion.** An
  iPhone photo is a grid of 512x512 tiles, which are independent. CABAC itself is serial, so
  tiles are the only large source of parallelism (a 12 MP photo went from 2.9 s to 0.65 s on
  12 cores). Stitching in YCbCr and converting once avoids seams from chroma upsampling per tile.
- **`clap`, `irot` and `imir` are applied to the RGB** after conversion, so crop offsets stay in
  the units the file states, including odd sizes such as 900x705.
- **Sizes are checked before allocating.** The `ispe` size must match the stream and picture
  area is capped, so a hostile file cannot ask for gigabytes. `HeifDeadline` lets a caller cancel
  a decode that is valid but very expensive.
- **Fail fast with two exception types** instead of best-effort decoding, so a composite generator
  can fall through cleanly.
- **Immutable records and small structs** for syntax models and parameters (`BlockInfo`, `TuNode`,
  `Segment`): they keep method signatures short and make the decode steps independent.
- **Default scaling lists** are real iPhone content (they use them without sending lists); the
  tables in `Hevc/ScalingListData.cs` were checked against libavcodec.
- **Deblocking only handles boundary strength 2.** Every edge of an intra picture has it.

## Verification

- `x265` streams (8/10 bit, 4:0:0, CTB 16/32/64, cropping, scaling lists, transform skip, QP
  deltas, lossless, tc/beta offsets, edge and band SAO) are compared sample for sample with the
  output of `ffmpeg`; the expected MD5 values are in the tests.
- 4:2:2 (macOS screenshots) is verified with x265 streams, bit exact against ffmpeg with and without
  deblocking, SAO, chroma QP offsets and lossless coding. A 4:2:2 chroma block is two square blocks
  on top of each other, predicted one after the other, with its own intra mode table (Table 8-3).
  The ffmpeg output of the macOS screenshot (HEIF `clap` crop) has its chroma shifted two rows, so
  that file is compared with Apple ImageIO instead (mean difference 0.14).
- Real iPhone files: Y, Cb and Cr are bit exact against ffmpeg. The final RGB differs from
  ffmpeg's swscale by 0.33 on average, because chroma is upsampled differently (bilinear here).
  Apple ImageIO (`sips`) agrees with this decoder within 0.19.
- **Do not use ffmpeg's grid output as the reference.** For several iPhone files its `xstack`
  output interleaves tile rows wrongly. Every tile of those files was compared with a
  per-stream ffmpeg decode instead, and was bit identical.
- Fuzzing: tens of thousands of truncated and corrupted streams and HEIC files only end in the
  two exception types and never hang.

## Known limits

- Tiles in the coded video are implemented but untested on real streams (x265 cannot write
  them); multiple slices likewise.
- The managed decoder is slower than a native one, and a decode holds several full-size buffers.
  `HeifDecodeThumbnailGenerator` therefore runs at most `ProcessorCount / 4` decodes at once.

## Tests

`starskytest/starsky.foundation.heifdecode`. Most tests use small HEIC files and HEVC streams
built in memory. Tests on real files are skipped (inconclusive) unless the environment variable
`STARSKY_HEIC_SAMPLES` points to a folder with `.heic` files; files this decoder does not
support (for example 4:4:4) are skipped.

```bash
cd "$(git rev-parse --show-toplevel)/starsky" && STARSKY_HEIC_SAMPLES=/path/to/heic \
  dotnet run --project starskytest/starskytest.csproj -- --filter "FullyQualifiedName~heifdecode"
```
