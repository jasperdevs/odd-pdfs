"""Draws the logo and the name, and writes every file that is made from them.

    python -m pip install shapely==2.1.2 pillow==12.2.0
    python scripts/make-logo.py

The logo is OddSnap's burst with a page in the middle: tapered rays with round ends, round inner corners, one white
shape on one red tile. Red is the color of OddPDFs in the Odd family: the shape is always white, and each app has its own
color. Lengths are in OddSnap's units: the shape lies around 256, 256, and a tile of 1024 pixels
shows it 1.7236 times as large.
"""
import math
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


def burst(wide=256, high=336, corner=(204, 223), side=216, top=229, widths=(124, 38, 112, 46, 100, 44)):
    parts = [box(MIDDLE - wide / 2, MIDDLE - high / 2, MIDDLE + wide / 2, MIDDLE + high / 2)]
    parts += [ray(x * 58, y * 96, x * corner[0], y * corner[1], *widths[:2]) for x in (-1, 1) for y in (-1, 1)]
    parts += [ray(x * 90, 0, x * side, 0, *widths[2:4]) for x in (-1, 1)]
    parts += [ray(0, y * 120, 0, y * top, *widths[4:]) for y in (-1, 1)]
    return round_ends(round_inside(unary_union(parts), 25), 11)


def page(left, top, right, bottom, fold, gap=0):
    """A page with a folded corner. With a gap, the part that is folded over is a triangle of its own."""
    if not gap:
        return round_ends(Polygon([(left, top), (right - fold, top), (right, top + fold), (right, bottom), (left, bottom)]), 10)
    x, y = right - fold - gap, top + fold + gap
    sheet = round_inside(round_ends(Polygon([(left, top), (x, top), (x, y), (right, y), (right, bottom), (left, bottom)]), 13), 9)
    corner = round_ends(Polygon([(right - fold, top - 6), (right + 6, top + fold), (right - fold, top + fold)]), 8)
    return unary_union([sheet, corner])


LOGO = burst().difference(page(172, 135, 340, 377, 64, 30))
# Below 40 pixels the folded corner has no room for its gap, so there it is only cut off. At 16 and 20 pixels the edges
# of the page also lie between two pixels, and the shape is a little fuller.
SMALL = burst().difference(page(178, 137, 334, 375, 62))


def tiny(size):
    unit = 1 / (SCALE * size)  # one pixel
    half = {16: (2, 3), 20: (2.5, 4), 24: (3, 5)}[size]
    left, right = MIDDLE - half[0] * unit, MIDDLE + half[0] * unit
    top, bottom = MIDDLE - half[1] * unit, MIDDLE + half[1] * unit
    fold = 1.6 * unit
    hole = Polygon([(left, top), (right - fold, top), (right, top + fold), (right, bottom), (left, bottom)])
    return burst(wide=2 * (half[0] + 1.9) * unit, high=2 * (half[1] + 1.7) * unit, widths=(118, 50, 104, 58, 96, 56)).difference(hole)


# The name. The two d's are OddSnap's, the other letters have the same weight, corners and slightly crooked lines.

DD = (
    "M349.4 -211.9Q356 -218 365 -217.6L415 -215.4Q424 -215 423.6 -224L420.4 -305Q420 -314 429 -314.9L489 -321.1Q498 -322 498.1 -313L501.9 -8Q502 1 493 1.2L439 2.8Q430 3 427.3 0.3L426.7 -0.3Q424 -3 415 -2.4L361 1.4Q352 2 345.5 -4.3L296.5 -51.7Q290 -58 290.7 -67L297.3 -155Q298 -164 304.6 -170.1Z"
    "M365.5 -136.4Q359.5 -136.1 359.8 -130.1L362.3 -82.2Q362.6 -76.2 368.6 -76.5L426.5 -79.6Q432.5 -79.9 432.2 -85.9L429.7 -133.8Q429.4 -139.8 423.4 -139.5Z"
    "M581.4 -211.9Q588 -218 597 -217.6L647 -215.4Q656 -215 655.6 -224L652.4 -305Q652 -314 661 -314.9L721 -321.1Q730 -322 730.1 -313L733.9 -8Q734 1 725 1.2L671 2.8Q662 3 659.3 0.3L658.7 -0.3Q656 -3 647 -2.4L593 1.4Q584 2 577.5 -4.3L528.5 -51.7Q522 -58 522.7 -67L529.3 -155Q530 -164 536.6 -170.1Z"
    "M597.5 -136.4Q591.5 -136.1 591.8 -130.1L594.3 -82.2Q594.6 -76.2 600.6 -76.5L658.5 -79.6Q664.5 -79.9 664.2 -85.9L661.7 -133.8Q661.4 -139.8 655.4 -139.5Z"
)
LETTERS = [
    # P and its hole
    ([(754, -300), (944, -308), (996, -254), (992, -148), (940, -92), (842, -96), (845, 1), (759, 4)], 9),
    ([(840, -231), (912, -234), (914, -169), (842, -166)], 6),
    # D and its hole
    ([(1016, -306), (1206, -301), (1268, -240), (1264, -58), (1200, 4), (1013, -2)], 9),
    ([(1100, -229), (1181, -226), (1178, -74), (1098, -77)], 6),
    # F
    ([(1288, -302), (1490, -309), (1493, -231), (1375, -228), (1376, -191), (1470, -194), (1467, -117), (1378, -115), (1381, 1), (1293, 4)], 9),
    # s
    ([(1558, -218), (1710, -213), (1703, -150), (1590, -151), (1590, -136), (1662, -124), (1714, -92), (1716, -48), (1668, 3), (1508, -3), (1514, -66), (1634, -63), (1635, -80), (1554, -90), (1510, -122), (1506, -166)], 9),
]


def rounded(points, r):
    """The corners of OddSnap's letters: straight up to r before a corner, then a curve around it."""
    def towards(a, b, far):
        long = math.dist(a, b)
        far = min(far, long / 2)
        return f"{a[0] + (b[0] - a[0]) * far / long:.1f} {a[1] + (b[1] - a[1]) * far / long:.1f}"

    parts = []
    for i, at in enumerate(points):
        before, after = points[i - 1], points[(i + 1) % len(points)]
        parts.append(f"{'L' if i else 'M'}{towards(at, before, r)}Q{at[0]} {at[1]} {towards(at, after, r)}")
    return "".join(parts) + "Z"


NAME = DD + "".join(rounded(points, r) for points, r in LETTERS)
O = "translate(-98 -354.8) scale(0.79)"  # where the logo stands as the O
NAME_BOX = "-72 -354 1792 404"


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
    for name, color in (("white", "#fff"), ("red", red)):
        write(assets / f"oddpdfs-name-{name}.svg", f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="{NAME_BOX}" fill="{color}" fill-rule="evenodd"><path transform="{O}" d="{d}"/><path d="{NAME}"/></svg>\n')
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
    write(ROOT / "site/src/components/shapes.ts", f"""// Written by scripts/make-logo.py. Change it there.

/** The logo's shape, around 256, 256. */
export const LOGO = "{d}";

/** The letters after the O. The two d's are OddSnap's. */
export const NAME = "{NAME}";

/** Where the logo stands as the O of the name, and what the name fits in. */
export const O = "{O}";
export const NAME_BOX = "{NAME_BOX}";
""")


if __name__ == "__main__":
    main()
