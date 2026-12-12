# starsky.foundation.heifdecode

Pure managed HEIC/HEIF decoder (no NuGet packages, no native libraries). **Work in progress:**
nothing here renders pixels yet.

| Milestone | Status |
|---|---|
| 1. ISOBMFF/HEIF container: items, `iloc` (methods 0-2), `iref`, `ipco`/`ipma`, grid and overlay, `irot`/`imir`/`clap`, `colr`, aux and thumbnail items | done (`Container/`) |
| 2. HEVC bitstream headers: NAL/RBSP, SPS (VUI, HRD, scaling lists, RPS), PPS (tiles, range extension), intra slice segment header (the VPS is not needed and ignored) | done (`Hevc/`) |
| 3. CABAC and intra coding-tree syntax | done (tiles untested on real streams: x265 cannot produce them; PCM and transform_skip_context are rejected) |
| 4. Reconstruction (intra prediction, scaling, transforms) | done, bit-exact vs ffmpeg on unfiltered x265 streams (8/10-bit, 4:0:0, scaling lists, transform skip, QP deltas, bypass); real files only smoke-tested until the loop filters exist |
| 5. Deblocking and SAO | done, bit-exact vs ffmpeg on 8 x265 streams (8/10-bit, 4:0:0, tc/beta offsets, edge and band SAO); multiple slices and tiles are implemented but untested on real streams |
| 6. Grid, colour, orientation | done: `HeifDecoder.Decode` returns RGB with crop, rotation and mirror applied. Y, Cb and Cr of all six iPhone files are bit-exact vs ffmpeg; RGB differs from swscale by 0.33 on average (chroma upsampling). No ICC to sRGB conversion, overlays (`iovl`) not decoded, alpha untested on a real file |
| 7. Performance, hardening, wiring | done: tiles and colour conversion run in parallel (12 MP iPhone photo in about 0.65 s on 12 cores, was 2.9 s); 40k mutated streams and files end in InvalidData/NotSupported; `HeifDecodeThumbnailGenerator` behind `HeifDecodeThumbnail` (default on) |

Scope: still pictures (intra only), 8 and 10 bit, 4:2:0 and 4:0:0. Everything else throws
`NotSupportedException`; corrupt input throws `InvalidDataException`.

Real iPhone HEIC files are a grid of 512x512 `hvc1` tiles (CTB 32, SAO, `cu_qp_delta`, **default scaling
lists**, wavefront entry points) plus a 4:0:0 HDR gain map. The default scaling list tables in
`Hevc/ScalingListData.cs` were checked against the tables in libavcodec.

Tests: `starskytest/starsky.foundation.heifdecode`. They use small HEIC files built in memory
(single image, grid, alpha, rotated); no sample files or environment variable are needed.
