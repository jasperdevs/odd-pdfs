"""Draws the logo and the name, and writes every file that is made from them.

    python -m pip install shapely==2.1.2 pillow==12.2.0 fonttools uharfbuzz numpy
    git clone https://github.com/jasperdevs/odd-suite ../odd-suite
    python scripts/make-logo.py

The logo is OddSnap's burst with a page in the middle: tapered rays with round ends, round inner corners, one white
shape on one red tile. Red is the color of OddPDFs in the Odd family: the shape is always white, and each app has its own
color. Lengths are in OddSnap's units: the shape lies around 256, 256, and a tile of 1024 pixels
shows it 1.7236 times as large.
"""
import math
import os
import re
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw
from shapely.geometry import MultiPolygon, Polygon, box
from shapely.ops import unary_union

RED = (194, 20, 27)  # #C2141B, and nothing else but white
SCALE, CORNER = 1.7236 / 1024, 232 / 1024
MIDDLE = 256
ROOT = Path(__file__).resolve().parent.parent


# The shape

def round_ends(shape, r):
    return shape.buffer(-r, quad_segs=12).buffer(r, quad_segs=12)


def round_inside(shape, r):
    return shape.buffer(r, quad_segs=12).buffer(-r, quad_segs=12)


def ray(x0, y0, x1, y1, from_width, to_width):
    """A ray from the middle outwards that gets thinner. The points are measured from the middle."""
    turn = math.atan2(y1 - y0, x1 - x0) + math.pi / 2
    c, s, a, b = math.cos(turn), math.sin(turn), from_width / 2, to_width / 2
    points = [(x0 + c * a, y0 + s * a), (x1 + c * b, y1 + s * b), (x1 - c * b, y1 - s * b), (x0 - c * a, y0 - s * a)]
    return Polygon([(x + MIDDLE, y + MIDDLE) for x, y in points])


def burst(wide=256, high=330, corner=(200, 219), side=216, top=229, widths=(120, 45, 112, 45, 104, 45)):
    parts = [box(MIDDLE - wide / 2, MIDDLE - high / 2, MIDDLE + wide / 2, MIDDLE + high / 2)]
    parts += [ray(x * 58, y * 96, x * corner[0], y * corner[1], *widths[:2]) for x in (-1, 1) for y in (-1, 1)]
    parts += [ray(x * 90, 0, x * side, 0, *widths[2:4]) for x in (-1, 1)]
    parts += [ray(0, y * 120, 0, y * top, *widths[4:]) for y in (-1, 1)]
    return round_ends(round_inside(unary_union(parts), 18), 12.2)


def page(left, top, right, bottom, fold, gap=0):
    """A page with a folded corner. With a gap, the part that is folded over is a triangle of its own."""
    if not gap:
        return round_ends(Polygon([(left, top), (right - fold, top), (right, top + fold), (right, bottom), (left, bottom)]), 10)
    x, y = right - fold - gap, top + fold + gap
    sheet = round_inside(round_ends(Polygon([(left, top), (x, top), (x, y), (right, y), (right, bottom), (left, bottom)]), 13), 9)
    corner = round_ends(Polygon([(right - fold, top - 6), (right + 6, top + fold), (right - fold, top + fold)]), 9.5)
    return unary_union([sheet, corner])


LOGO = burst().difference(page(172, 140, 340, 372, 70, 40))
# Below 40 pixels the folded corner has no room for its gap, so there it is only cut off. At 16 and 20 pixels the edges
# of the page also lie between two pixels, and the shape is a little fuller.
SMALL = burst().difference(page(178, 141, 334, 371, 62))


def tiny(size):
    unit = 1 / (SCALE * size)  # one pixel
    half = {16: (2, 3), 20: (2.5, 4), 24: (3, 5)}[size]
    left, right = MIDDLE - half[0] * unit, MIDDLE + half[0] * unit
    top, bottom = MIDDLE - half[1] * unit, MIDDLE + half[1] * unit
    fold = 1.6 * unit
    hole = Polygon([(left, top), (right - fold, top), (right, top + fold), (right, bottom), (left, bottom)])
    return burst(wide=2 * (half[0] + 1.9) * unit, high=2 * (half[1] + 1.7) * unit, widths=(118, 50, 104, 58, 96, 56)).difference(hole)


# The name: Oddface, the font of the Odd family, with the logo as its O. Made by the family's own script.

SUITE = Path(os.environ.get("ODD_SUITE", ROOT.parent / "odd-suite"))  # github.com/jasperdevs/odd-suite


def name(color):
    out = Path(tempfile.gettempdir()) / "oddpdfs-name.svg"
    subprocess.run([sys.executable, "-B", str(SUITE / "font/wordmark.py"), "OddPDFs", str(ROOT / "assets/oddpdfs-square.svg"), str(out), "--color", color], check=True, stdout=subprocess.DEVNULL)
    text = out.read_text(encoding="utf-8")
    out.unlink()
    return text


# The files

def polygons(shape):
    return list(shape.geoms) if isinstance(shape, MultiPolygon) else [shape]


def path(shape):
    rings = [ring for polygon in polygons(shape.simplify(0.05)) for ring in (polygon.exterior, *polygon.interiors)]
    return "".join("M" + "L".join(f"{x:.1f} {y:.1f}" for x, y in list(ring.coords)[:-1]) + "Z" for ring in rings)


def picture(shape, size, tile=True, margin=0.0):
    """Drawn eight times as large and made smaller, for smooth edges."""
    much = 8 if size < 1024 else 4
    whole = size * much
    inner = whole * (1 - 2 * margin)
    im = Image.new("RGBA", (whole, whole), (*(RED if tile else (255, 255, 255)), 0))
    if tile:
        edge = whole * margin
        ImageDraw.Draw(im).rounded_rectangle((edge, edge, whole - edge - 1, whole - edge - 1), inner * CORNER, fill=(*RED, 255))
    mask = Image.new("L", (whole, whole), 0)
    draw = ImageDraw.Draw(mask)
    place = lambda ring: [((x - MIDDLE) * SCALE * inner + whole / 2, (y - MIDDLE) * SCALE * inner + whole / 2) for x, y in ring.coords]
    for polygon in polygons(shape):
        draw.polygon(place(polygon.exterior), fill=255)
        for hole in polygon.interiors:
            draw.polygon(place(hole), fill=0)
    im.paste((255, 255, 255, 255), (0, 0), mask)
    return im.resize((size, size), Image.Resampling.BOX)


def for_size(size):
    return tiny(size) if size in (16, 20, 24) else SMALL if size < 40 else LOGO


def write(file, text):
    file.parent.mkdir(parents=True, exist_ok=True)
    file.write_text(text, encoding="utf-8", newline="\n")


def main():
    assets, app, site = ROOT / "assets", ROOT / "src/OddPdfs/Assets", ROOT / "site/public/assets/site"
    for folder in (assets / "linux", app, site):
        folder.mkdir(parents=True, exist_ok=True)
    d = path(LOGO)
    red = "#c2141b"
    move = f'translate(512 512) scale({SCALE * 1024:.4f}) translate(-{MIDDLE} -{MIDDLE})'
    write(assets / "oddpdfs-square.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1024 1024"><rect width="1024" height="1024" rx="232" fill="{red}"/><path fill="#fff" fill-rule="evenodd" transform="{move}" d="{d}"/></svg>\n')
    mark = f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="16 16 480 480"><path fill="#fff" fill-rule="evenodd" d="{d}"/></svg>\n'
    write(assets / "oddpdfs-mark.svg", mark)
    for kind, color in (("white", "#ffffff"), ("red", red)):
        write(assets / f"oddpdfs-name-{kind}.svg", name(color))
    picture(LOGO, 1024).save(assets / "oddpdfs-square.png", optimize=True)
    # Apple's icons keep a margin of 100 of 1024 pixels around them.
    mac = picture(LOGO, 1024, margin=100 / 1024)
    mac.save(assets / "oddpdfs-mac.png", optimize=True)
    mac.save(app / "oddpdfs.icns", append_images=[picture(for_size(size), size, margin=100 / 1024) for size in (32, 64, 128, 256, 512)])
    for size in (16, 24, 32, 48, 64, 128, 256, 512):
        picture(for_size(size), size).save(assets / f"linux/oddpdfs-{size}.png", optimize=True)
    picture(LOGO, 512).save(app / "oddpdfs.png", optimize=True)

    icons = [picture(for_size(size), size) for size in (16, 20, 24, 32, 40, 48, 64, 128, 256)]
    for file in (app / "oddpdfs.ico", site / "favicon.ico"):
        icons[-1].save(file, sizes=[icon.size for icon in icons], append_images=icons[:-1])

    write(site / "logo.svg", mark)
    write(site / "burst.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="-40 -40 592 592"><path fill="#d6302e" fill-rule="evenodd" transform="rotate(-14 256 256)" d="{d}"/></svg>\n')
    outline = path(Polygon(polygons(LOGO)[0].exterior))
    write(site / "ring.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 512 512"><path fill="none" stroke="#f1564d" stroke-width="22" stroke-linejoin="round" d="{outline}"/></svg>\n')
    picture(LOGO, 1024).save(site / "oddpdfs-square.png", optimize=True)
    for size in (192, 512):
        picture(LOGO, size).save(site / f"icon-{size}.png", optimize=True)
    fits, burst, at, letters = re.search(r'viewBox="([^"]+)".*?class="burst"[^>]* d="([^"]+)"/><path transform="([^"]+)" d="([^"]+)"', name("currentColor")).groups()
    write(ROOT / "site/src/components/shapes.ts", f"""// Written by scripts/make-logo.py. Change it there.

/** The logo's shape, around 256, 256. */
export const LOGO = "{d}";

/** The name in Oddface: the logo as its O, the letters after it and how far right they stand, and what all of it fits in. */
export const NAME_O = "{burst}";
export const NAME = "{letters}";
export const NAME_AT = "{at}";
export const NAME_BOX = "{fits}";
""")


if __name__ == "__main__":
    main()
