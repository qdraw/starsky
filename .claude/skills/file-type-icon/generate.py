#!/usr/bin/env python3
"""Generate baseline-file-<ext>-24px.svg icons with the label outlined in Gloriola Std Bold.

Usage (needs fonttools, install in a throwaway venv, never in the repo):
  python3 -m venv /tmp/fvenv && /tmp/fvenv/bin/pip -q install fonttools
  /tmp/fvenv/bin/python generate.py <outdir> <ext>[=LABEL] ...
Example: generate.py starsky/starsky/clientapp/src/style/images heic meta_json=JSON
"""
import os
import sys

from fontTools.pens.boundsPen import BoundsPen
from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

FONT = os.path.expanduser("~/Library/Fonts/GloriolaStd-Bold.otf")
SIZE = 7.2447  # font size of the original icons
CX, CY = 41.05, 14.45  # centre of the black label field (viewBox starts at x=31)
MAX_W = 14.0  # widest ink that still fits the field

# page outline + black label field, shared with the original icons
SHAPE = (
    '<path d="m46 2h-8c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2v-12zm-8 18v-16h7v5h5v11z"/>'
    '<path d="m34.8 10.1h12.3s2.3-.1 2.3 1.9 0 5 0 5 0 1.8-2.4 1.8c-3.6 0-11.2 0-12.4 0-1.7 0-1.9-1.7-1.9-1.7v-5.1c.1 0 .2-1.9 2.1-1.9z"/>'
)

font = TTFont(FONT)
glyphs = font.getGlyphSet()
cmap = font.getBestCmap()
upm = font["head"].unitsPerEm


def layout(names, size, pen, ox=0.0, oy=0.0):
    s, x = size / upm, ox
    for n in names:
        glyphs[n].draw(TransformPen(pen, (s, 0, 0, -s, x, oy)))
        x += glyphs[n].width * s


def make(outdir, ext, label):
    names = [cmap[ord(c)] for c in label.upper()]
    bp = BoundsPen(glyphs)
    layout(names, SIZE, bp)
    b = bp.bounds
    size = min(SIZE, SIZE * MAX_W / (b[2] - b[0]))  # shrink only when too wide
    bp = BoundsPen(glyphs)
    layout(names, size, bp)
    b = bp.bounds
    pen = SVGPathPen(glyphs, ntos=lambda v: ("%.2f" % v).rstrip("0").rstrip("."))
    layout(names, size, pen, CX - (b[0] + b[2]) / 2, CY - (b[1] + b[3]) / 2)
    svg = (
        '<svg enable-background="new 0 0 24 24" viewBox="31 0 24 24" xmlns="http://www.w3.org/2000/svg">'
        f'{SHAPE}<path fill="#fff" d="{pen.getCommands()}"/></svg>\n'
    )
    with open(os.path.join(outdir, f"baseline-file-{ext}-24px.svg"), "w") as f:
        f.write(svg)


if __name__ == "__main__":
    out = sys.argv[1]
    for arg in sys.argv[2:]:
        ext, _, label = arg.partition("=")
        make(out, ext, label or ext)
