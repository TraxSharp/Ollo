"""Draws the Ollo mark and its lockups in .github/brand.

    pip install fonttools
    python3 .github/brand/draw.py .github/brand path/to/JetBrainsMono-Bold.ttf

The mark is a recording becoming a note: three sound bars, then two lines of text. The wordmark is JetBrains Mono Bold
(SIL Open Font License), converted to outlines here so nothing that shows the logo needs the font. Edit the mark here
and rerun; do not edit the SVGs.
"""
import os
import sys

from fontTools.pens.svgPathPen import SVGPathPen
from fontTools.pens.transformPen import TransformPen
from fontTools.ttLib import TTFont

OUT, FONT = sys.argv[1], sys.argv[2]

INK = "#2347c8"          # on light backgrounds
INK_ON_DARK = "#8fa8ff"  # on dark backgrounds
TEXT = "#16191f"
TEXT_ON_DARK = "#e8eaef"
TILE_INK = "#ffffff"     # the mark inside the icon tile, which is INK


def mark(color):
    """In a 100 x 100 box: three rounded sound bars (left), then two lines of a note (right)."""
    bars = "".join(
        f'<rect x="{x}" y="{50 - h / 2}" width="11" height="{h}" rx="5.5"/>'
        for x, h in ((6, 34), (23, 64), (40, 46))
    )
    lines = '<rect x="60" y="34" width="34" height="11" rx="5.5"/><rect x="60" y="55" width="24" height="11" rx="5.5"/>'
    return f'<g fill="{color}">{bars}{lines}</g>'


font = TTFont(FONT)
glyphs = font.getGlyphSet()
cmap = font.getBestCmap()
upem = font["head"].unitsPerEm


def text_path(s, x, baseline, size):
    scale = size / upem
    pen = SVGPathPen(glyphs)
    for ch in s:
        name = cmap[ord(ch)]
        glyphs[name].draw(TransformPen(pen, (scale, 0, 0, -scale, x, baseline)))
        x += glyphs[name].width * scale
    return pen.getCommands(), x


def lockup(mark_color, text_color):
    d, end = text_path("Ollo", 124, 74, 60)
    w = round(end + 6, 3)
    return (
        f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} 100" width="{w}" height="100" role="img" '
        f'aria-label="Ollo"><title>Ollo</title>{mark(mark_color)}<path d="{d}" fill="{text_color}"/></svg>\n'
    )


def write(name, svg):
    with open(os.path.join(OUT, name), "w") as f:
        f.write(svg)


write("lockup.svg", lockup(INK, TEXT))
write("lockup-on-dark.svg", lockup(INK_ON_DARK, TEXT_ON_DARK))
write("mark.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="100" height="100" role="img" aria-label="Ollo"><title>Ollo</title>{mark(INK)}</svg>\n')
write(
    "icon.svg",
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100" width="512" height="512" role="img" aria-label="Ollo">'
    f'<title>Ollo</title><rect width="100" height="100" rx="22" fill="{INK}"/>'
    f'<g transform="translate(14 14) scale(0.72)">{mark(TILE_INK)}</g></svg>\n',
)
