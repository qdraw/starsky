---
name: file-type-icon
description: Generate or regenerate the per-file-type placeholder icons (baseline-file-<ext>-24px.svg) shown in the clientapp list view when an item has no thumbnail yet, and wire them into the CSS. Use when a new ImageFormat/file extension is added or an icon needs fixing.
---

# File-type icons

Icons live in `starsky/starsky/clientapp/src/style/images/baseline-file-<ext>-24px.svg`.
Each is a page outline with a black label field and the extension in white, drawn as
outlined paths from **Gloriola Std Bold** (no `<text>`, no font dependency at runtime).
Never commit; leave that to the user.

## Steps

1. Generate (fonttools only in a throwaway venv, never add it to the repo). The font is
   expected at `~/Library/Fonts/GloriolaStd-Bold.otf`.
   ```bash
   python3 -m venv /tmp/fvenv && /tmp/fvenv/bin/pip -q install fonttools
   /tmp/fvenv/bin/python .claude/skills/file-type-icon/generate.py \
     starsky/starsky/clientapp/src/style/images <ext>[=LABEL] ...
   ```
   Letters are centred on the ink bounds and shrink only when wider than the field
   (long labels like MJPEG/WEBP get smaller). `meta_json` uses label `JSON`.
2. In `starsky/starsky/clientapp/src/style/css/21-archive-folder.css` add, next to the
   others, one rule per type:
   `.list-image-box > .box-content.isDirectory-false > .img-box--<ext> { background-image: url("../images/baseline-file-<ext>-24px.svg"); }`
   and add the selector to the `prefers-color-scheme: dark` `filter: invert(100%)` list.
3. If the format is new, check `list-image.tsx` (supported-format list) and the
   `ImageFormat` enum in `src/interfaces/IFileIndexItem.ts`.
4. Check the result: render with `qlmanage -t -s 200 -o /tmp/out <file>.svg`, and run
   `npx prettier --check` on the CSS from `starsky/starsky/clientapp`.
