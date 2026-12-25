"""The files for the race, the same ones every time: python scripts/speed/files.py <folder>   (needs Pillow)

long.pdf        3,000 pages of text, a photo on every tenth. The first and the last page have a loud color, so that a
                program that watches the screen can tell when they are there.
part-01..20.pdf 100 pages each, a photo on every tenth, to be put together.
"""
import io, pathlib, random, sys, zlib
from PIL import Image, ImageFilter

WORDS = ("garden water stone river morning letter window paper autumn harbor lantern meadow copper engine silver thunder "
         "village winter orchard bridge candle feather island market needle ocean pepper quarry ribbon saddle timber valley").split()
FIRST, LAST, WANTED = (255, 0, 160), (0, 190, 255), "zanzibar"


def photo(random_):
    small = Image.new("RGB", (40, 30))
    small.putdata([tuple(random_.randrange(256) for _ in range(3)) for _ in range(1200)])
    large = small.resize((1600, 1200), Image.BICUBIC)
    grain = Image.effect_noise((1600, 1200), 24).convert("RGB")
    out = io.BytesIO()
    Image.blend(large, grain, 0.25).filter(ImageFilter.SMOOTH).save(out, "JPEG", quality=85)
    return out.getvalue()


def write(path, count, seed, loud=False):
    random_ = random.Random(seed)
    places = []
    with open(path, "wb") as file:
        file.write(b"%PDF-1.5\n%\xe2\xe3\xcf\xd3\n")

        def add(body):
            places.append(file.tell())
            file.write(b"%d 0 obj\n" % len(places) + body + b"\nendobj\n")
            return len(places)

        def stream(data, about=b""):
            return b"<<" + about + b"/Length %d>>\nstream\n" % len(data) + data + b"\nendstream"

        add(b"<</Type/Catalog/Pages 2 0 R>>")
        # Known only at the end, but its size is: every page is the third object after the one before, or the fourth.
        kids, number = [], 4
        for page in range(count):
            number += 3 if page % 10 == 5 else 2
            kids.append(number - 1)
        add(b"<</Type/Pages/Count %d/Kids[%s]>>" % (count, b" ".join(b"%d 0 R" % kid for kid in kids)))
        add(b"<</Type/Font/Subtype/Type1/BaseFont/Helvetica/Encoding/WinAnsiEncoding>>")
        for page in range(count):
            has_photo = page % 10 == 5
            color = FIRST if loud and page == 0 else LAST if loud and page == count - 1 else None
            text = []
            if color:
                text.append("%.3f %.3f %.3f rg 0 0 595 842 re f 0 g" % tuple(part / 255 for part in color))
            text.append("BT /F1 18 Tf 60 780 Td (Page %d) Tj /F1 11 Tf 0 -30 Td 15 TL" % (page + 1))
            for line in range(18 if has_photo else 44):
                words = [random_.choice(WORDS) for _ in range(11)]
                if loud and page == count - 1 and line == 20:
                    words[4] = WANTED
                text.append("(%s) '" % " ".join(words))
            text.append("ET")
            if has_photo:
                text.append("q 475 0 0 356 60 60 cm /P Do Q")
                picture = add(stream(photo(random_), b"/Type/XObject/Subtype/Image/Width 1600/Height 1200/BitsPerComponent 8/ColorSpace/DeviceRGB/Filter/DCTDecode"))
            content = add(stream(zlib.compress("\n".join(text).encode()), b"/Filter/FlateDecode"))
            made = add(b"<</Type/Page/Parent 2 0 R/MediaBox[0 0 595 842]/Contents %d 0 R/Resources<</Font<</F1 3 0 R>>%s>>>>" % (content, b"/XObject<</P %d 0 R>>" % picture if has_photo else b""))
            assert made == kids[page]
        table = file.tell()
        file.write(b"xref\n0 %d\n0000000000 65535 f \n" % (len(places) + 1) + b"".join(b"%010d 00000 n \n" % place for place in places))
        file.write(b"trailer\n<</Size %d/Root 1 0 R>>\nstartxref\n%d\n%%%%EOF\n" % (len(places) + 1, table))


if __name__ == "__main__":
    to = pathlib.Path(sys.argv[1])
    to.mkdir(parents=True, exist_ok=True)
    write(to / "long.pdf", 3000, 1, loud=True)
    for n in range(1, 21):
        write(to / f"part-{n:02}.pdf", 100, 100 + n)
    for file in sorted(to.glob("*.pdf"))[:2]:
        print(file.name, round(file.stat().st_size / 1e6, 1), "MB")
