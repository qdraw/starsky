---
description: "Specification of the Starsky FileHash: how the base32 MD5 file hash is calculated, including the MP4 mdat rule, the zero-padding quirk of the sub-path storage and test vectors."
title: "FileHash Specification: Base32 MD5 File Hash"
sidebar_label: "FileHash specification"
---

# FileHash specification

The **FileHash** is the identity of a file in Starsky. It is stored in the database (`FileIndex`,
`ImportIndex`, thumbnails, …), is the name of the generated thumbnails and does not change when a
file is renamed or moved. This page is the normative description of the algorithm, written so that it
can be ported to another language and give a byte-identical result.

> The hash is **not** a hash of the whole file. It is calculated over a fixed-size *prefix* of the
> file (or the video payload of an MP4). It is not meant for security.

Reference implementation (the source of truth if this page and the code disagree):

| Part | File |
| --- | --- |
| Entry point, standard hash | `starsky.foundation.storage/Services/FileHash.cs` |
| MP4 rule | `starsky.foundation.storage/Services/Mp4FileHasher.cs` |
| Base32 | `starsky.foundation.storage/Services/Base32.cs` |
| MP4 detection | `starsky.foundation.platform/Helpers/ExtensionRolesHelper.cs`, `ExtensionRaw.cs` |
| Reading the prefix | `StorageSubPathFilesystem.ReadStream`, `StorageHostFullPathFilesystem.ReadStream` |
| CLI to print hashes | `starskyfilehashcli` (`dotnet run --project starskyfilehashcli -- <files or folders>`) |

## Result

A string of **26 characters** `A–Z` and `2–7` (an MD5 of 16 bytes, Base32 encoded, no padding).
Example: `L2L5CBP7HTYSIH45NGSG3CJF3Q`. It is case-insensitive by design.

When a file does not exist, or hashing times out (default 30 s), Starsky does not fail but returns a
random value `Base32(27 random bytes) + "_T"` and marks it as *not real*. A port should treat this as
an error or reproduce that behaviour explicitly; it can never be reproduced bit by bit.

## Algorithm

```text
hash(file):
  head   = readPrefix(file, 160)               # only for detection
  probe  = head copied into a zero-filled buffer of 400 bytes
  if isMp4(probe):
      video = readPrefix(file, 1290 * 1024)    # 1 320 960 bytes
      h = mp4Hash(video)
      if h is not empty: return h
      # otherwise: fall through to the standard hash
  data = readPrefix(file, 114 688)             # 112 KiB
  return base32(md5(data))
```

### `readPrefix(file, n)` — two variants

Starsky has two storage back-ends that read the prefix differently. **They give different hashes for
files shorter than `n`.**

| Back-end | Used for | Behaviour |
| --- | --- | --- |
| `StorageSubPathFilesystem` | files inside the storage folder (the library): indexing, sync, import of library paths | allocates a buffer of exactly `n` bytes, reads what exists, and **the rest stays `0x00`**. The stream is always `n` bytes long. |
| `StorageHostFullPathFilesystem` | files addressed by a full host path (e.g. import from outside the library) | returns exactly the bytes that were read: `min(n, fileSize)` bytes, no padding. |

For files of at least `n` bytes both variants are identical. Database values created by the library
back-end use the **zero-padded** variant. A 0-byte file therefore has the hash of 114 688 zero bytes in
that variant and the hash of the empty input in the other.

### Standard hash

`base32(md5(data))` where `data` is the prefix of `114 688` bytes (`FileHash.MaxReadSize`).

### MP4 detection (`isMp4`)

Detection works on the 400-byte `probe`. The checks run **in this order** and the first match decides;
only an MP4 verdict switches to the MP4 rule:

1. starts with `BM`, `GIF` or `89 50 4E 47` → not MP4
2. `ExtensionRaw.Detect` finds a RAW/HEIC/CR3 format → not MP4. In short, any of: `FOVb` (X3F); `49 49 55 00` (RW2);
   little-endian TIFF with `CR` `02 00` at offset 8 (CR2); `ftypcrx ` or an `ftyp` box with major brand
   `heic`, `heix`, `hevc`, `hevx`, `mif1`, `msf1` at offset 4; the text `FUJI` anywhere in the probe
   (case-insensitive); a TIFF header whose first IFD contains the DNG version tag (50706), or a `Make`/`Model`
   (tags 0x010F/0x0110) that contains a known maker name, or one of the markers below anywhere in the probe
3. a TIFF header (`II*\0` or `MM\0*`) → not MP4
4. starts with a JPEG signature `FF D8 FF` + `E0`, `E1`, `DB`, `ED` or `EE` → not MP4
5. starts with `<x:xmpmeta` or `<?xpacket`, or is XML (after BOM/whitespace) that starts with `<` and contains `<gpx` → not MP4
6. MPEG-4 check (needs 8 bytes): `ftypcrx ` or a HEIC brand → not MP4; `ftypM4A ` at offset 4 → not MP4
   (audio); `ftyp` at offset 4 → **MP4**; `ftypisom` at offset 0 → **MP4**

Markers (case-insensitive substring of the probe, used when the IFD has no usable tags):
`PANASONIC`, `SONY`, `NIKON`, `FUJIFILM`, `FUJI`, `OLYMP`, `PENTAX`, `CR3`, `CR2`, `X3F`, `DNG`.
Makers (substring of the upper-cased `Make` value): `PANASONIC`, `SONY`, `NIKON`, `FUJIFILM`, `FUJI`,
`OLYMPUS`, `OLYMP`, `PENTAX`, `LEICA`, `SAMSUNG`, `APPLE`.

Because the detection reads only the file content, **the file extension is never used**.

### MP4 hash (`mp4Hash`)

Input is the in-memory prefix `S` of 1 320 960 bytes (padded with zeros in the sub-path variant, shorter
for small files in the host variant). All integers are big-endian.

1. Walk the top-level atoms from position `0`:
   - Read 8 bytes. If fewer than 8 remain, stop. `size = u32`, `type = 4 ASCII bytes` (bytes above 127 become `?`).
   - `size == 0`: the atom extends to the end of `S`: `atomSize = len(S) - atomStart`, header 8.
   - `size == 1`: read 8 more bytes (stop if fewer): `atomSize = u64` (read as a signed 64-bit value), header 16.
   - otherwise `atomSize = size`, header 8.
   - `dataOffset` = position directly after the header.
   - `payload = atomSize - header`. **If `payload < 0`, abort: the MP4 rule fails** (standard hash is used).
   - If `type == "mdat"`, remember the atom.
   - If `payload != 0`, skip it: `position += min(payload, len(S) - position)` (a skip never leaves the stream).
     A payload of 0 (`wide`, `free`, `skip`, …) just continues.
2. No `mdat` remembered → the MP4 rule fails.
3. Sort the remembered `mdat` atoms by `payload` descending (**stable**: equal sizes keep file order).
4. `budget = 1 048 576`. For each atom: skip if `payload <= 0`; `take = min(payload, budget)`; stop if `take <= 0`.
   Feed `S[dataOffset ..< dataOffset + take]` to MD5, but never beyond the end of `S`; subtract the number of bytes
   really fed from `budget`; stop when `budget <= 0`.
5. If zero bytes were fed → the MP4 rule fails. Otherwise the result is `base32(md5(all fed bytes))`.

Consequences: only video that lies inside the first 1290 KiB of the file counts, an `mdat` that starts after
that point is invisible (`moov` before `mdat` with a huge `moov` makes Starsky use the standard hash), and a
file whose `mdat` extends beyond the prefix is hashed up to the end of the prefix.

### Base32

RFC 4648 alphabet `ABCDEFGHIJKLMNOPQRSTUVWXYZ234567`, 5 bits per character, most significant bit first, the last
character is zero-padded on the right, **no `=` padding**. The empty input encodes to the empty string.

## Test vectors

Generated with the reference implementation. `pat(n, seed)` is the byte sequence `byte(i * 31 + 7 + seed)` for
`i` in `0..<n`. *Sub-path* is the zero-padded variant, *host* the unpadded one.

| File | Sub-path | Host |
| --- | --- | --- |
| `f01_small.bin` | `3DT24YB7JWSLQYWNW6PIQCUFIM` | `2L6IZT7JSSH2ZR6G2RYJQNLRGU` |
| `f02_empty.bin` | `O24XH55ZCCRCEVRBFRR23N5BAM` | `2QOYZWMPACZAJ2MABGMOZ6CCPY` |
| `f04_130k.bin` | `HCY56S5STTYV2KGQPM77JJLNIY` | `HCY56S5STTYV2KGQPM77JJLNIY` |
| `m01_basic.mp4` | `L2L5CBP7HTYSIH45NGSG3CJF3Q` | `L2L5CBP7HTYSIH45NGSG3CJF3Q` |
| `m05_size0_mdat.mp4` | `YPAF6ENDTUU7YZOH7MDB7KS45A` | `5RXIB7U2TZ6RSYIZ66HRAT7MVY` |
| `m06_no_mdat.mp4` | `2TC3PKNPHRZPQX4MUH622JDAPA` | `3X4EOOTNCHTJB4ZVULEYTVWXKU` |
| `m10_fuji_marker.mp4` | `5DHOTSVBLR4SHU4VIJ4TBXAT2M` | `34WTV5OUWANET62T6ROR7RHAJA` |
| `b02_mdat_2MB.mp4` | `AOKA4YI36HW7STCRDVJ733O5H4` | `AOKA4YI36HW7STCRDVJ733O5H4` |
Fixtures and the generator are in the Picadex repository (`Scripts/make_starsky_fixtures.py`):
`f01_small.bin` = `pat(100)`, `f02_empty.bin` = empty, `f04_130k.bin` = `pat(130000)`; `m01_basic.mp4` = `ftyp` +
`moov(pat(300,1))` + `mdat(pat(2000,2))`; `m05_size0_mdat.mp4` = `ftyp` + `mdat` with `size = 0` + `pat(777,7)`;
`m06_no_mdat.mp4` = `ftyp` + `moov(pat(500,8))` (falls back to the standard hash); `m10_fuji_marker.mp4` is a
video whose first 400 bytes contain `FUJIFILM`, so it is **not** treated as MP4 and uses the standard hash.
`ftyp` is `box("ftyp", "isom" 00 00 02 00 "isomiso2mp41")`.

## Verifying a port

```bash
dotnet run --project starsky/starskyfilehashcli -- --mode subpath <files or folders>
dotnet run --project starsky/starskyfilehashcli -- --mode host <files or folders>
```

The output is `mode<TAB>hash<TAB>real<TAB>path`. A port must match both modes for every file. The Swift port in
Picadex (`StarskyFileHash`) was checked against 134 real RAW and video files and 26 synthetic edge cases this way.

## Known quirks (kept on purpose, a different hash would orphan existing database rows)

- Padding differs between the two storage back-ends (see above).
- `Stream.Read` on a 0-length or missing file: a missing file gives a random `_T` hash, a 0-byte file the hash of padded zeros.
- MP4 detection ignores the extension: a `.mov` is MP4, a renamed JPEG is not.
- A video of which the first atoms are larger than 1290 KiB gets the standard (first 112 KiB) hash.
