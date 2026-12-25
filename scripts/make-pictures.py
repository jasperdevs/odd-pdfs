"""Makes the real pictures of the app for the website and the README, and the banner, badges and buttons of the README.

    python -m pip install pillow reportlab fonttools brotli playwright
    python scripts/make-pictures.py shots     writes made-up files, opens them in the real windows of the app
                                              (make-pictures.cs) and saves what the windows look like
                                              (needs the font of the website: npm ci in site)
    python scripts/make-pictures.py place     puts them on the brand's color, and draws banner, badges and buttons

The Actions run "Pictures" makes the shots on each of the three systems, with the letters that system has. They are in the
download of that run, and go into the folder "shots" in ODDPDFS_PICTURES_WORK before "place".

Everything in the files is made up here, so it can be shown anywhere. The color is the one of assets/oddpdfs-square.svg.
Nothing opens on the screen: the windows are drawn in memory, on a desktop that nobody sees when .claude/hidden.ps1 is there.
The buttons of the windows are the system's and not the app's, so they are drawn here, where the app leaves room for them.
"""
import io
import json
import os
import random
import re
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
WORK = Path(os.environ.get("ODDPDFS_PICTURES_WORK") or Path(tempfile.gettempdir()) / "oddpdfs-pictures")
SOURCE = Path(os.environ.get("ODDPDFS_PICTURES_SOURCE") or ROOT)  # where the app is built, which may be a copy
FILES, SHOTS = WORK / "files", WORK / "shots"


# The made-up files

INK, SOFT, RULE, PAPER = "#1B1F24", "#6B747E", "#D9DDE3", "#FFFFFF"
SKIES = {"warm": ("#FFE3C2", "#E98B5A", "#8A3B2F"), "green": ("#D3EBDD", "#4FA57C", "#1C5B45"), "grey": ("#E3E6EA", "#9AA5B1", "#4A5563")}


def fonts():
    """The font of the website, in the weights that the files need."""
    from fontTools.ttLib import TTFont
    from fontTools.varLib.instancer import instantiateVariableFont
    folder = WORK / "fonts"
    folder.mkdir(parents=True, exist_ok=True)
    made = {}
    for name, weight in (("Text", 400), ("Medium", 600), ("Head", 700)):
        made[name] = folder / f"Onest-{weight}.ttf"
        if not made[name].exists():
            font = TTFont(ROOT / "site/node_modules/@fontsource-variable/onest/files/onest-latin-wght-normal.woff2")
            font.flavor = None
            instantiateVariableFont(font, {"wght": weight}, inplace=True)
            for record in font["name"].names:  # or they would all be taken for the same font
                if record.nameID in (1, 3, 4, 6, 16):
                    record.string = f"Onest{name}"
            font.save(made[name])
    return made


class Paper:
    """A PDF whose places are counted from the top left, in points."""

    def __init__(self, name, width=420, height=594, title=None):
        from reportlab.pdfbase import pdfmetrics
        from reportlab.pdfbase.ttfonts import TTFont
        from reportlab.pdfgen import canvas
        for font, path in fonts().items():
            if font not in pdfmetrics.getRegisteredFontNames():
                pdfmetrics.registerFont(TTFont(font, str(path)))
        self.c = canvas.Canvas(str(FILES / name), pagesize=(width, height), invariant=1)
        self.c.setTitle(title or name.removesuffix(".pdf"))
        self.width, self.height, self.edge = width, height, 40

    def next(self):
        self.c.showPage()

    def save(self):
        self.c.save()

    def text(self, x, y, text, size=12.5, font="Text", color=INK, right=False):
        self.c.setFillColor(color)
        self.c.setFont(font, size)
        (self.c.drawRightString if right else self.c.drawString)(x, self.height - y, text)

    def head(self, text, y=66, chapter=False):
        if chapter:
            self.c.bookmarkPage(text)
            self.c.addOutlineEntry(text, text, 0)
        self.text(self.edge, y, text, 23, "Head")
        return y + 30

    def paragraph(self, text, y, width=None, size=12.5, leading=20, x=None, color=INK):
        from reportlab.lib.utils import simpleSplit
        x = self.edge if x is None else x
        for line in simpleSplit(text, "Text", size, width or self.width - 2 * self.edge):
            self.text(x, y, line, size, color=color)
            y += leading
        return y + 8

    def box(self, x, y, width, height, color, round=0, line=None, thick=1):
        self.c.setFillColor(color or PAPER)
        if line:
            self.c.setStrokeColor(line)
            self.c.setLineWidth(thick)
        self.c.roundRect(x, self.height - y - height, width, height, round, stroke=1 if line else 0, fill=1 if color else 0)

    def line(self, x0, y0, x1, y1, color=SOFT, thick=1):
        self.c.setStrokeColor(color)
        self.c.setLineWidth(thick)
        self.c.line(x0, self.height - y0, x1, self.height - y1)

    def circle(self, x, y, r, color):
        self.c.setFillColor(color)
        self.c.circle(x, self.height - y, r, stroke=0, fill=1)

    def hills(self, x, y, width, height, kind="warm", round=0):
        """A landscape without a photographer."""
        sky, far, near = SKIES[kind]
        c, k = self.c, width / 90
        c.saveState()
        p = c.beginPath()
        p.roundRect(x, self.height - y - height, width, height, round)
        c.clipPath(p, stroke=0, fill=0)
        self.box(x, y, width, height, sky)
        self.circle(x + 60 * k, y + height * .3, 7 * k, PAPER)
        for color, points in ((far, [(0, .75), (22, .36), (39, .64), (52, .45), (90, .92)]), (near, None)):
            c.setFillColor(color)
            p = c.beginPath()
            at = lambda px, py: (x + px * k, self.height - y - height * py)
            p.moveTo(*at(0, 1.01))
            if points:
                for point in points:
                    p.lineTo(*at(*point))
            else:
                p.lineTo(*at(0, .86))
                p.curveTo(*at(18, .62), *at(34, .7), *at(48, .82))
                p.curveTo(*at(62, .93), *at(76, .87), *at(90, .74))
            p.lineTo(*at(90, 1.01))
            c.drawPath(p, stroke=0, fill=1)
        c.restoreState()

    def bars(self, x, y, width, height, values, colors=("#7FB38A", "#2F6B4F")):
        step = width / len(values)
        for i, value in enumerate(values):
            self.box(x + i * step, y + height * (1 - value), step * .66, height * value, colors[value > .6], 3)
        self.line(x, y + height + .5, x + width - step * .34, y + height + .5, RULE)


FILLER = [
    "We went through the numbers twice, once in the morning and once after lunch, and they were the same both times.",
    "Most of what we planned in spring is done. What is left needs dry weather and two more pairs of hands.",
    "The old shed stays where it is. Taking it down would cost more than it is worth, and somebody lives under it.",
    "Everybody who helped gets a key, a cup, and a say in what is planted where.",
]


def filler(paper, y, parts, start=0):
    for i in range(parts):
        y = paper.paragraph(FILLER[(start + i) % len(FILLER)], y)
    return y


class ScriptAction:
    """What a file with a script has inside."""
    def format(self, document):
        return b'<</S/JavaScript/JS(app.launchURL("https://example.com/"))>>'


def make_files():
    FILES.mkdir(parents=True, exist_ok=True)

    p = Paper("Trip to Lisbon.pdf")
    y = p.head("Four days in Lisbon")
    p.hills(p.edge, y - 8, 340, 170, "warm", 4)
    y = p.paragraph("Day one starts at the river. Take the old tram up the hill, get off too late, and walk back down through the narrow streets.", y + 190)
    p.paragraph("The best view is behind the church, and it is free. Bring something to eat.", y)
    for i in range(5):
        p.next()
        filler(p, p.head(f"Day {i + 1}"), 3, i)
    p.save()

    p = Paper("Rental agreement.pdf")
    y = p.head("Rental agreement")
    y = p.paragraph("Between Tomas Berg, who owns the flat, and Nora Lindqvist, who will live in it.", y)
    p.paragraph("The flat is on the second floor of 14 Harbour Street in Easton. It has three rooms, a kitchen, and a balcony to the west.", y)
    p.next()
    y = p.head("Money")
    y = p.paragraph("The rent is due on the first day of each month. The deposit is two months' rent.", y)
    y = p.paragraph("The owner can keep part of the deposit for repairs, and has to show the bills for it.", y)
    y = p.paragraph("Everything else comes back within 30 days.", y)
    y = p.head("Moving out", y + 38)
    y = p.paragraph("Tell the owner three months before you leave, in writing. An email is enough.", y)
    y = p.paragraph("Paint the walls only if you changed the color. The carpet has to be cleaned by a company.", y)
    p.paragraph("Hand over all keys, also the ones you had made yourself.", y)
    p.next()
    y = p.head("The house")
    y = p.paragraph("Bikes go into the cellar and not into the hall. The bins are emptied on Tuesdays.", y)
    p.paragraph("After the last day the owner has a month to give the deposit back.", y)
    p.next()
    y = p.head("Signatures")
    p.paragraph("Both have read the agreement and get a copy of it.", y)
    for x, name in ((40, "Nora Lindqvist"), (220, "Tomas Berg")):
        p.line(x, 196, x + 156, 196)
        p.text(x, 212, name, 10, color=SOFT)
    p.save()

    p = Paper("Bread recipes.pdf", 420, 540)
    for i, (name, kind) in enumerate((("Slow bread", "warm"), ("Flat bread", "green"), ("Rye", "grey"))):
        y = p.head(name)
        y = p.paragraph("500 g flour, 350 g water, 10 g salt, and a spoon of starter.", y)
        y = p.paragraph("Stir it at night and cover it with a cloth. In the morning it is twice as large, and so is the mess.", y)
        p.paragraph("Fold it four times, let it rest for an hour, and bake it in a hot pot with the lid on.", y)
        p.next()
        p.hills(0, 0, 420, 540, kind)
        p.next()
    p.save()

    p = Paper("Coffee machine manual.pdf")
    chapters = {3: "Before you start", 8: "Your first coffee", 12: "Cleaning", 31: "When it leaks", 40: "Parts"}
    for number in range(1, 49):
        name = chapters.get(number)
        y = p.head(name or "Coffee machine manual", chapter=bool(name))
        if number == 12:
            y = p.paragraph("Once a week, take out the tray and rinse it with warm water. Nothing in this machine likes soap.", y)
            y = p.paragraph("How long the parts last between two cleanings, in weeks:", y)
            p.bars(56, y, 330, 130, (.3, .45, .8, 1, .7, .4))
            for i, part in enumerate(("Tray", "Ring", "Filter", "Pump", "Lid", "Hose")):
                p.text(58 + i * 55, y + 148, part, 10, color=SOFT)
        else:
            filler(p, y, 3, number)
        p.text(380, 566, str(number), 10, color=SOFT, right=True)
        p.next()
    p.save()

    p = Paper("A long night.pdf")
    for number in range(1, 9):
        y = p.head(f"Chapter {number + 15}")
        for part in ("It was past two, and the lamp was the only light left in the street. She turned the page more quietly than she had to.",
                     "Outside, somebody laughed and then remembered what time it was.",
                     "One more chapter, she thought, and knew it was not true. The kettle had been cold for an hour, and the cat had given up on her.",
                     "Then the telephone rang."):
            y = p.paragraph(part, y)
        p.next()
    p.save()

    p = Paper("Report.pdf")
    y = p.head("The year in the garden")
    filler(p, y, 4)
    p.next()
    y = p.head("What grew")
    p.bars(40, y, 340, 210, (.25, .5, .4, .85, 1, .7))
    filler(p, y + 246, 2, 1)
    p.next()
    filler(p, p.head("What did not"), 4, 2)
    p.next()
    p.hills(40, 40, 340, 230, "green", 4)
    filler(p, 306, 2, 3)
    p.next()
    y = p.head("Who helps when")
    for i, (day, who) in enumerate((("Monday", "Nora"), ("Tuesday", "Tomas"), ("Wednesday", "Ines"), ("Thursday", "Nobody"), ("Friday", "Emil"), ("Saturday", "Everybody"))):
        p.box(40, y - 4 + i * 62, 340, 48, "#EEF3EF", 5)
        p.text(56, y + 25 + i * 62, day, font="Medium")
        p.text(200, y + 25 + i * 62, who)
    p.next()
    y = p.head("Money")
    p.bars(40, y, 340, 130, (.9, .7, .5, .62, .3, .2))
    filler(p, y + 166, 3)
    p.next()
    p.hills(40, 40, 340, 230, "warm", 4)
    filler(p, 306, 2, 1)
    p.next()
    filler(p, p.head("Next year"), 4, 1)
    p.save()

    p = Paper("Garden plan.pdf")
    p.head("The garden")
    p.box(40, 96, 340, 250, None, 0, "#8C96A1", 2.2)
    p.line(255, 96, 255, 170, "#8C96A1", 2.2)
    p.line(255, 170, 380, 170, "#8C96A1", 2.2)
    p.line(40, 210, 140, 210, "#8C96A1", 2.2)
    p.line(140, 210, 140, 346, "#8C96A1", 2.2)
    for x, y, r in ((198, 134, 20), (318, 272, 28)):
        p.circle(x, y, r, "#BFE0CC")
    for x, y, name in ((290, 138, "Terrace"), (68, 240, "Shed")):
        p.text(x, y, name, 11, color=SOFT)
    p.save()

    p = Paper("Application.pdf")
    p.head("Application")
    for y, name in ((106, "Name"), (142, "Phone"), (178, "Why do you want to join?")):
        p.text(40, y, name)
    p.line(86, 110, 380, 110, RULE)
    p.line(90, 146, 380, 146, RULE)
    for y in (212, 246):
        p.line(40, y, 380, y, RULE)
    p.save()

    p = Paper("First draft.pdf")
    y = p.head("The lighthouse")
    y = p.paragraph("The boat left at six. By seven, the coast was a thin line, and by eight there was only the noise of the engine.", y)
    y = p.paragraph("Nobody had thought of bringing a map. It did not seem like the kind of trip that needs one.", y)
    p.paragraph("Emil sat at the front and counted birds. He was at eleven when the light went on, two hours too early.", y)
    p.save()

    from reportlab.lib.colors import HexColor
    p = Paper("Registration.pdf")
    p.head("Registration")
    form = p.c.acroForm
    for label, name, x, y, width in (("First name", "first", 40, 100, 162), ("Last name", "last", 218, 100, 162), ("Street", "street", 40, 158, 162), ("City", "city", 218, 158, 162)):
        p.text(x, y, label, 10, color=SOFT)
        form.textfield(name=name, tooltip=label, x=x, y=p.height - y - 34, width=width, height=26, borderWidth=1, borderColor=HexColor("#C9CED6"), fillColor=HexColor("#FFFFFF"), textColor=HexColor(INK), fontSize=12, forceBorder=True)
    for i, (label, name) in enumerate((("I would like a parking space", "parking"), ("I bring a dog", "dog"), ("Send me the newsletter", "news"))):
        y = 234 + i * 30
        form.checkbox(name=name, tooltip=label, x=40, y=p.height - y, size=17, borderWidth=1, borderColor=HexColor("#C9CED6"), fillColor=HexColor("#FFFFFF"), textColor=HexColor(INK), buttonStyle="check", forceBorder=True)
        p.text(66, y - 4, label)
    p.save()

    p = Paper("Order form.pdf")
    p.head("Order form")
    y = p.paragraph("The shop put a script into this file. It wants to open a website as soon as somebody reads it.", 104)
    p.box(40, y, 340, 62, "#FFF4D6", 6)
    p.text(56, y + 27, "Nothing opened?", font="Medium")
    p.text(56, y + 47, "Then your app does not run scripts.")
    for i, (what, price) in enumerate((("Garden chair, green", "48.00"), ("Table, round", "120.00"), ("Lamp", "35.00"))):
        p.text(40, y + 116 + i * 32, what)
        p.text(380, y + 116 + i * 32, price, right=True)
        p.line(40, y + 128 + i * 32, 380, y + 128 + i * 32, RULE)
    p.text(40, y + 222, "Together", font="Medium")
    p.text(380, y + 222, "203.00", font="Medium", right=True)
    p.c._doc.Catalog.OpenAction = ScriptAction()
    p.save()

    p = Paper("Statement.pdf")
    y = p.head("Statement")
    y = p.paragraph("On 3 May, Nora Lindqvist of 14 Harbour Street saw a green car leave the garage.", y)
    y = p.paragraph("She wrote down the number, EA 4471, and called Tomas Berg.", y)
    y = p.paragraph("The driver came back ten minutes later for his umbrella.", y)
    p.paragraph("Nora Lindqvist can be reached at 555 0142.", y)
    p.next()
    filler(p, p.head("Notes"), 2)
    p.save()

    for name, title in (("Tax 2026.pdf", "Tax return"), ("Contract, signed.pdf", "Contract")):
        p = Paper(name)
        y = p.head(title)
        y = p.paragraph("Signed by both sides on 2 March." if "signed" in name else "For the year 2026, with everything that belongs to it.", y)
        filler(p, y, 4)
        p.next()
        filler(p, p.head("More of it"), 3)
        p.save()

    make_photos()
    make_letter()
    drawn = re.search(r'const SIGNATURE = "([^"]+)"', (ROOT / "site/src/components/App.tsx").read_text("utf8"))[1]
    (FILES / "signature.txt").write_text(" ".join(f"{x:.2f} {y:.2f}" for x, y in flatten(drawn)))


def flatten(path):
    """The points along a path of M, c and C."""
    numbers = lambda part: [float(n) for n in re.findall(r"-?\d*\.?\d+", part)]
    x = y = 0
    points = []
    for kind, part in re.findall(r"([MCc])([^MCc]*)", path):
        values = numbers(part)
        if kind == "M":
            x, y = values
            points.append((x, y))
            continue
        for i in range(0, len(values), 6):
            six = values[i:i + 6]
            ends = [(six[k] + (x if kind == "c" else 0), six[k + 1] + (y if kind == "c" else 0)) for k in (0, 2, 4)]
            for step in range(1, 13):
                t = step / 12
                points.append(tuple((1 - t) ** 3 * a + 3 * (1 - t) ** 2 * t * b + 3 * (1 - t) * t * t * c + t ** 3 * d for a, b, c, d in zip((x, y), *ends)))
            x, y = ends[2]
    return points


def landscape(width, height, seed, kind):
    """A picture with the soft colors and the grain of a photo, so that making it smaller has something to do."""
    from PIL import Image, ImageChops, ImageDraw, ImageFilter
    random.seed(seed)
    sky, far, near = SKIES[kind]
    rgb = lambda c: tuple(int(c[i:i + 2], 16) for i in (1, 3, 5))
    mix = lambda a, b, t: tuple(round(x + (y - x) * t) for x, y in zip(a, b))
    image = Image.new("RGB", (width, height))
    draw = ImageDraw.Draw(image)
    for y in range(height):
        draw.line([(0, y), (width, y)], fill=mix(mix(rgb(far), (255, 255, 255), .15), rgb(sky), min(1, y / height * 1.7)))
    draw.ellipse([width * .62, height * .07, width * .73, height * .07 + width * .11], fill=(255, 252, 240))
    layers = 6
    for layer in range(layers):
        t = layer / (layers - 1)
        base, tall = height * (.42 + .1 * layer), height * (.16 - .015 * layer)
        points, value = [], random.random()
        waves = [(random.uniform(.6, 1.6) * 2 ** k, random.random() * 6.28, .5 ** k) for k in range(7)]
        import math
        for x in range(0, width + 4, 4):
            points.append((x, base - tall * sum(a * math.sin(x / width * 6.28 * f + o) for f, o, a in waves)))
        draw.polygon([(0, height), *points, (width, height)], fill=mix(mix(rgb(far), rgb(sky), .55), rgb(near), t))
        if layer >= 3:  # trees, which show at once when a picture gets softer
            for _ in range(260):
                x, y = random.choice(points)
                size = height * random.uniform(.012, .03) * (1 + layer * .3)
                y += random.uniform(0, tall)
                color = mix(mix(rgb(far), rgb(near), min(1, t + .15)), (0, 0, 0), random.uniform(.05, .35))
                draw.polygon([(x, y - size * 2.4), (x - size * .55, y), (x + size * .55, y)], fill=color)
    grain = Image.effect_noise((width, height), 13).convert("RGB")
    return ImageChops.add(image.filter(ImageFilter.GaussianBlur(.6)), grain, 1, -128)


def make_photos():
    from reportlab.lib.utils import ImageReader
    p = Paper("Holiday photos.pdf", 594, 420)
    for i, kind in enumerate(("warm", "green", "grey", "warm", "green", "grey")):
        data = io.BytesIO()
        picture = landscape(1700, 1105, i + 3, kind)
        picture.save(data, "JPEG", quality=90)
        if i < 3:
            picture.resize((1200, 780)).save(FILES / f"Photo {i + 1}.jpg", quality=92)
        p.c.drawImage(ImageReader(data), 27, 35, 540, 351)
        p.next()
    p.save()


def make_letter():
    """A page that is only a picture, as from a scanner."""
    from PIL import Image, ImageDraw, ImageFilter, ImageFont
    from reportlab.lib.utils import ImageReader
    serif = next(path for path in ("C:/Windows/Fonts/georgia.ttf", "/System/Library/Fonts/Supplemental/Georgia.ttf", "/usr/share/fonts/truetype/dejavu/DejaVuSerif.ttf") if os.path.exists(path))
    width, height = 1750, 2475
    sheet = Image.new("RGB", (width, height), "#EFEADD")
    draw, font, y = ImageDraw.Draw(sheet), ImageFont.truetype(serif, 62), 250
    for part in ("Dear Anna,", "The harvest was better than last year, and the roof has held. Father says the winter will be mild, but he says that every time.",
                 "The red cow had twins in March. We named them after you and your sister, and they do not listen either.",
                 "Come in spring, when the road is dry.", "Your brother, Emil"):
        line = ""
        for word in part.split() + [None]:
            if word is None or draw.textlength(f"{line} {word}", font) > width - 420:
                draw.text((200, y), line, "#3B3630", font)
                y, line = y + 98, ""
            line = f"{line} {word}".strip()
        y += 46
    sheet = sheet.rotate(1.1, Image.BICUBIC, fillcolor="#E2DCCB").filter(ImageFilter.GaussianBlur(.8))
    grain = Image.effect_noise((width, height), 14).convert("RGB")
    from PIL import ImageChops
    data = io.BytesIO()
    ImageChops.add(sheet, grain, 1, -128).save(data, "JPEG", quality=88)
    p = Paper("Old letter, scanned.pdf")
    p.c.drawImage(ImageReader(data), 0, 0, 420, 594)
    p.save()


# The windows

PROJECT = """<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>{framework}</TargetFramework>
    <AssemblyName>{name}</AssemblyName>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <OutputType>Exe</OutputType>
    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>
    <NoWarn>$(NoWarn);WPF0001;WFO0003;CA1416;CS0067;NU1605</NoWarn>
    {more}
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="{source}/src/{app}" />
    <Compile Include="{root}/scripts/make-pictures.cs" />
    <Compile Include="{source}/src/{tests}/AppThread.cs" />
    <Using Include="System.IO" />
    {items}
  </ItemGroup>
</Project>
"""


def run(command, seconds):
    """Where nobody sees it, and without taking the computer from whoever uses it."""
    quiet = ROOT / ".claude/hidden.ps1"
    if quiet.exists():
        command = ["pwsh", "-NoProfile", "-File", str(quiet), "-TimeoutSeconds", str(seconds), "-Folder", str(WORK), "-Run", subprocess.list2cmdline(command)]
    done = subprocess.run(command, cwd=WORK, capture_output=True, text=True, encoding="utf8", errors="replace")
    print("\n".join(done.stdout.splitlines()[-60:]))
    return done.returncode


def take_shots(systems, only):
    SHOTS.mkdir(parents=True, exist_ok=True)
    source, root = SOURCE.as_posix(), ROOT.as_posix()
    quiet_desktop = f'<Compile Include="{source}/external/odd-snap/src/OddSnap.Desktop.Tests/QuietDesktop.cs" />'
    kinds = {
        "windows": dict(name="OddPdfs.Tests", framework="net9.0-windows10.0.19041.0", app="OddPdfs/OddPdfs.csproj", tests="OddPdfs.Tests", items="",
                        more="<UseWPF>true</UseWPF><UseWindowsForms>true</UseWindowsForms><DefineConstants>$(DefineConstants);WPF</DefineConstants>"),
        "others": dict(name="OddPdfs.Desktop.Tests", framework="net9.0", app="OddPdfs.Desktop/OddPdfs.Desktop.csproj", tests="OddPdfs.Desktop.Tests", more="",
                       items=f'<PackageReference Include="Avalonia.Headless" Version="12.2.2" />{quiet_desktop}'),
    }
    failed = 0
    for kind in systems or kinds:
        folder = WORK / kind
        folder.mkdir(exist_ok=True)
        (folder / "pictures.csproj").write_text(PROJECT.format(source=source, root=root, **kinds[kind]), "utf8")
        failed |= run(["dotnet", "build", str(folder / "pictures.csproj"), "-maxcpucount:4", "-v", "q", "-nologo", "-o", str(folder / "out")], 900)
        if not failed:
            os.environ["ODDPDFS_TEST_PICTURES"] = str(SHOTS)
            failed |= run([str(folder / "out" / (kinds[kind]["name"] + (".exe" if os.name == "nt" else ""))), str(FILES), str(SHOTS), *only], 900)
    return failed


# The pictures

W, H = 1200, 800
WINDOW = 960  # how wide a window is in its own units. The shots have SHARP pixels for each of them.
SHARP = 2.125


def colors():
    """The color of the logo, and its shades in the family's design."""
    solid = re.search(r'fill="(#[0-9a-f]{6})"', (ROOT / "assets/oddpdfs-square.svg").read_text("utf8"))[1]
    shades = {"#c2141b": dict(light="#d6302e", dark="#91020d", soft="#ff8b7f", faint="#fec4bc", band="#fcf1ef", tint="#f7deda", shadow="rgb(50 0 4 / .5)")}
    return dict(solid=solid, **shades[solid])


def logo_path():
    return re.search(r'<path[^>]*? d="([^"]+)"', (ROOT / "assets/oddpdfs-mark.svg").read_text("utf8"))[1]


def backdrop(width, height, *logos):
    """The ground with large logos on it, a shade lighter. Each: x and y of its middle, its size, and how it is turned."""
    c, path = colors(), logo_path()
    drawn = "".join(f'<path fill="{c["light"]}" fill-rule="evenodd" transform="translate({x} {y}) rotate({turn}) scale({size / 512}) translate(-256 -256)" d="{path}"/>' for x, y, size, turn in logos)
    return f'<svg style="position:absolute;inset:0" width="{width}" height="{height}" viewBox="0 0 {width} {height}"><rect width="{width}" height="{height}" fill="{c["solid"]}"/>{drawn}</svg>'


def buttons(system, dark, width):
    """What the system draws on the window: its three buttons."""
    ink = "#fff" if dark else "#1b1b1b"
    if system == "windows":
        x = width - 138
        return (f'<path fill="none" stroke="{ink}" d="M{x + 18} 16.500h10M{x + 64.5} 11.500h9v9h-9zM{x + 110} 11l10 10m0-10-10 10"/>')
    if system == "linux":
        ring = "rgb(255 255 255 / .1)" if dark else "rgb(0 0 0 / .08)"
        x = [width - 94, width - 58, width - 22]
        return "".join(f'<circle cx="{at}" cy="23" r="12" fill="{ring}"/>' for at in x) + (
            f'<path fill="none" stroke="{ink}" stroke-width="1.3" d="M{x[0] - 4} 23.500h8M{x[1] - 3.5} 19.500h7v7h-7zM{x[2] - 3.5} 19.500l7 7m0-7-7 7"/>')
    return "".join(f'<circle cx="{25 + i * 23}" cy="{26 if width > 700 else 16}" r="7" fill="{color}"/>' for i, color in enumerate(("#ff5f57", "#febc2e", "#28c840")))


def data(path):
    import base64
    return "data:image/png;base64," + base64.b64encode(path.read_bytes()).decode()


def window(shot, x, y, scale=1.0, title=None, clip=None, above_another=False):
    """A shot with what the system adds: round corners, an edge, a shadow, the buttons, and the title of a small window."""
    from PIL import Image
    c = colors()
    system, look, _ = shot.split("-", 2)
    dark = look == "dark"
    with Image.open(SHOTS / f"{shot}.png") as image:
        width, height = image.width / SHARP, image.height / SHARP
    above = 0 if title is None else {"windows": 36, "linux": 46, "mac": 32}[system]
    radius = {"windows": 8, "linux": 15, "mac": 16}[system]
    ground, ink = ("#202020" if system == "windows" else "#202021", "#fff") if dark else ("#f3f3f3" if system == "windows" else "#fafafb", "#1b1b1b")
    bar = ""
    if title is not None:
        place = {"windows": "text-align:left;padding-left:16px", "linux": "text-align:center;font-weight:700", "mac": "text-align:center;font-weight:600"}[system]
        only_close = f'<path fill="none" stroke="{ink}" d="M{width - 28} 13l10 10m0-10-10 10"/>' if system == "windows" else buttons(system, dark, width)
        face = "Onest" if system == "mac" else "Segoe UI Variable Text,Segoe UI"  # Apple's own letters are not on other computers
        bar = f'<div style="height:{above}px;line-height:{above}px;font:400 12.5px/{above}px {face};{place};color:{ink}">{title}</div><svg style="position:absolute;top:0;left:0" width="{width}" height="{above}">{only_close}</svg>'
    else:
        bar = f'<svg style="position:absolute;top:0;left:0;z-index:1" width="{width}" height="46">{buttons(system, dark, width)}</svg>'
    # The shot is see-through where the glass is. There goes one plain grey, and never the color behind the window.
    if system == "mac" and title is None:
        ground = "#26272b" if dark else "#ececee"
    edge = "rgb(255 255 255 / .16)" if dark else "rgb(0 0 0 / .12)"
    return (f'<div style="position:absolute;left:{x}px;top:{y}px;width:{width}px;height:{(clip or height) + above}px;transform:scale({scale});transform-origin:0 0;border-radius:{radius}px;'
            f'overflow:hidden;background:{ground};box-shadow:0 0 0 1px {edge},0 {30 / scale}px {80 / scale}px {"rgb(0 0 0 / .35)" if above_another else c["shadow"]}">{bar}'
            f'<img src="{data(SHOTS / f"{shot}.png")}" style="display:block;position:relative;width:{width}px;height:{height}px"></div>')


def pointer(x, y, size=1.0):
    return f'<svg style="position:absolute;left:{x}px;top:{y}px;filter:drop-shadow(0 3px 4px rgb(0 0 0 / .35))" width="{44 * size}" height="{66 * size}" viewBox="0 0 14 21"><path d="M1 1v16l3.800-3.600 2.500 5.900 2.500-1.100-2.500-5.700h5.200z" fill="#000" stroke="#fff" stroke-width="1.300" stroke-linejoin="round"/></svg>'


def scenes():
    """What is in each picture. A window reaches over the lower edge, so that it can be larger."""
    behind = (backdrop(W, H, (1010, 250, 1050, 14)),)
    page = lambda shot, more="": [*behind, window(shot, 60, 64, 1.125), more]
    full = lambda shot: f'<img style="position:absolute;inset:0;width:{W}px;height:{H}px;object-fit:cover" src="{data(SHOTS / (shot + ".png"))}">'
    small = lambda shot, title, x, y, scale, above_another=False: window(shot, x, y, scale, title, above_another=above_another)
    return {
        "tabs": page("mac-dark-tabs"),
        "search": page("mac-dark-search"),
        "contents": page("mac-dark-contents"),
        "dark-pages": [*page("mac-dark-night"), f'<div style="position:absolute;inset:0;clip-path:polygon(62% 0,100% 0,100% 100%,50% 100%)">{page("mac-dark-night-on")[1]}</div>'],
        "two-pages": page("mac-dark-two-pages"),
        "reorder": page("mac-dark-reorder", pointer(372, 576)),
        "turn": page("mac-dark-turn"),
        "extract": page("mac-dark-extract"),
        "highlight": page("mac-dark-highlight"),
        "draw": page("mac-dark-draw"),
        "text": page("mac-dark-text"),
        "notes": page("mac-dark-notes"),
        "forms": page("mac-dark-forms"),
        "sign": page("mac-dark-sign", small("mac-dark-sign-dialog", "New signature", 624, 336, 1.03, True)),
        "black-out": page("mac-dark-black-out"),
        "password": page("mac-dark-password", small("mac-dark-password-dialog", "Password", 266, 290, 1.4, True)),
        "signed": page("mac-dark-signed", small("mac-dark-signed-dialog", "This file is signed", 266, 290, 1.4, True)),
        "smaller": [*behind, small("mac-dark-smaller-dialog", "Make smaller", 256, 46, 1.17)],
        "merge": [*behind, small("mac-dark-merge-dialog", "Merge files", 210, 130, 1.5)],
        "scans": page("mac-dark-scans"),
        "remembers": page("mac-dark-remembers"),
        "split": page("mac-dark-split", small("mac-dark-split-dialog", "Split", 330, 250, 1.4, True)),
        "insert": page("mac-dark-insert"),
        "scripts": page("mac-dark-scripts"),
        "pictures-to-pdf": page("mac-dark-pictures-to-pdf"),
        "pdf-to-pictures": page("mac-dark-pdf-to-pictures", small("mac-dark-pdf-to-pictures-dialog", "Save pages as pictures", 330, 200, 1.3, True)),
        "change-text": page("mac-dark-change-text"),
        "stamps": page("mac-dark-stamps"),
        "crop": page("mac-dark-crop"),
        "compare": page("mac-dark-compare"),
        "read-aloud": page("mac-dark-read-aloud"),
        "full-screen": [behind[0], full("mac-dark-full-screen-show")],
        "page-numbers": [*behind, small("mac-dark-page-numbers-dialog", "Page numbers", 200, 90, 1.25)],
        "to-word": page("mac-dark-to-word", small("mac-dark-to-word-dialog", "Export", 330, 230, 1.4, True)),
        "print": page("mac-dark-print", small("mac-dark-print-dialog", "Print", 330, 150, 1.3, True)),
    }


def browser():
    from playwright.sync_api import sync_playwright
    return sync_playwright()


def draw(page, parts, width, height, scale=1):
    """HTML as a picture."""
    from PIL import Image
    face = "".join(f'@font-face{{font-family:Onest;font-weight:{weight};src:url(data:font/ttf;base64,{__import__("base64").b64encode(fonts()[name].read_bytes()).decode()})}}' for name, weight in (("Text", 400), ("Medium", 600), ("Head", 700)))
    page.set_viewport_size({"width": width, "height": height})
    page.set_content(f'<style>{face}*{{box-sizing:border-box}}body{{margin:0;width:{width}px;height:{height}px;overflow:hidden;position:relative;font-family:Onest}}</style>{"".join(parts)}')
    page.wait_for_function("Promise.all([document.fonts.ready,...[...document.images].map(i=>i.decode())])")
    return Image.open(io.BytesIO(page.screenshot())).convert("RGB")


def save(image, path, quality=88, most=118_000):
    path.parent.mkdir(parents=True, exist_ok=True)
    while True:
        image.save(path, "WEBP", quality=quality, method=6)
        if path.stat().st_size <= most or quality < 60:
            break
        quality -= 4
    print(path.relative_to(ROOT).as_posix(), image.size, f"{path.stat().st_size / 1000:.0f} KB")


# The names are those of the website, and what the list of the tour says is what the README calls them.
NAMES = {
    "Read": {"tabs": "Tabs", "search": "Search", "contents": "Contents and links", "dark-pages": "Dark pages", "remembers": "Remembers the page", "two-pages": "Two pages at once",
             "compare": "Compare two versions", "full-screen": "Full screen", "read-aloud": "Read aloud"},
    "Pages": {"reorder": "Move pages", "merge": "Merge files", "split": "Split a file", "turn": "Turn and delete", "insert": "Add pages", "extract": "Take pages out",
              "crop": "Crop", "page-numbers": "Page numbers"},
    "Write": {"change-text": "Change the text", "highlight": "Highlight and underline", "draw": "Draw", "text": "Write on a page", "stamps": "Stamps", "notes": "Notes", "forms": "Fill in forms", "sign": "Sign"},
    "Protect": {"black-out": "Black out for real", "password": "Passwords", "signed": "Careful with signed files", "scripts": "Scripts never run"},
    "Convert": {"smaller": "Make files smaller", "scans": "Search scanned pages", "to-word": "PDF to Word", "pictures-to-pdf": "Pictures to PDF", "pdf-to-pictures": "PDF to pictures", "print": "Print"},
}
README = ROOT / "assets/readme"


def all_three():
    """The one arrangement of the family: Windows behind at the left, Linux behind at the right, the Mac in front."""
    k = 705 / WINDOW
    return [backdrop(1600, 827, (800, 560, 1500, 14)),
            window("windows-dark-three", 47, 47, k), window("linux-dark-three", 847, 47, k), window("mac-dark-three", 388, 195, 825 / WINDOW, above_another=True)]


def name_mark(height):
    """The name with the logo as its O."""
    text = (ROOT / "assets/oddpdfs-name-white.svg").read_text("utf8")
    return text.replace("<svg ", f'<svg style="display:block" height="{height}" ', 1)


def banner(width=1920, height=720):
    return [backdrop(width, height, (1500, 180, 1000, 14), (60, 640, 640, 14)),
            f'<div style="position:absolute;left:92px;top:196px">{name_mark(200)}</div>',
            '<div style="position:absolute;left:100px;top:432px;font:600 46px/60px Onest;color:#fff">A free PDF app for<br>Windows, Mac, and Linux</div>',
            window("mac-dark-three", 1010, 96, 1.3)]


def social(width=1280, height=640):
    """What shows when somebody shares a link to the website."""
    return [backdrop(width, height, (1040, 60, 700, 14), (130, 640, 460, 14)),
            f'<div style="position:absolute;left:62px;top:132px">{name_mark(122)}</div>',
            '<div style="position:absolute;left:64px;top:290px;font:600 46px/51px Onest;color:#fff">A free and open source<br>PDF app</div>',
            '<div style="position:absolute;left:64px;top:412px;font:400 26px/36px Onest;color:#fff">Windows, Mac, and Linux</div>',
            window("mac-dark-three", 590, 92, 1.12)]


def tour(page):
    """One picture for each feature, with its name in the list beside it."""
    c, width, height, wide = colors(), 1460, 520, 380
    rows, at = [], {}
    for group, features in NAMES.items():
        rows.append((None, group))
        for name, title in features.items():
            at[name] = len(rows)
            rows.append((name, title))
    frames = []
    for name, parts in scenes().items():
        top = min(0, max(height - len(rows) * 54 - 30, height / 2 - at[name] * 54 - 27))
        lines = "".join(f'<div style="height:54px;padding:4px 0"><div style="height:46px;line-height:46px;padding:0 18px;border-radius:8px;white-space:nowrap;'
                        + (f'font-size:21px;color:{c["faint"]}' if not key else f'font-size:26px;font-weight:600;background:#fff;color:{c["solid"]}' if key == name else "font-size:26px;color:#fff")
                        + f'">{title}</div></div>' for key, title in rows)
        side = width - wide
        shown = backdrop(side, height, (side - 60, 150, 760, 14)) + f'<div style="position:absolute;left:{(side - W * .68) / 2}px;top:0;width:{W}px;height:{H}px;transform-origin:0 0;transform:scale(.68)">{"".join(parts[1:])}</div>'
        frames.append(draw(page, [f'<div style="position:absolute;left:0;top:0;width:{wide}px;height:{height}px;background:{c["dark"]};overflow:hidden"><div style="position:absolute;left:14px;right:14px;top:{top + 15}px">{lines}</div></div>'
                                  f'<div style="position:absolute;left:{wide}px;top:0;width:{side}px;height:{height}px;overflow:hidden">{shown}</div>'], width, height))
    order = [name for features in NAMES.values() for name in features]
    frames = [frame for _, frame in sorted(zip(scenes(), frames), key=lambda pair: order.index(pair[0]))]
    path = README / "tour.webp"
    frames[0].save(path, "WEBP", save_all=True, append_images=frames[1:], duration=1900, loop=0, quality=82, method=6)
    print(path.relative_to(ROOT).as_posix(), len(frames), "pictures", f"{path.stat().st_size / 1000:.0f} KB")


# Badges and buttons. A picture on GitHub cannot load a font, so the letters are shapes (Onest, SIL Open Font License).

def letters(text, x, y, size, weight):
    from fontTools.pens.svgPathPen import SVGPathPen
    from fontTools.pens.transformPen import TransformPen
    from fontTools.ttLib import TTFont
    font = TTFont(fonts()[weight])
    glyphs, names, scale = font.getGlyphSet(), font.getBestCmap(), size / font["head"].unitsPerEm
    pen = SVGPathPen(glyphs, ntos=lambda n: f"{n:.1f}".rstrip("0").rstrip("."))
    for letter in text:
        glyph = glyphs[names[ord(letter)]]
        glyph.draw(TransformPen(pen, (scale, 0, 0, -scale, x, y)))
        x += glyph.width * scale
    return x, pen.getCommands()


LINE = 'fill="none" stroke="{0}" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"'
ICONS = {
    "windows": '<path fill="{0}" d="M1 1h10.500v10.500H1zM12.500 1H23v10.500H12.500zM1 12.500h10.500V23H1zM12.500 12.500H23V23H12.500z"/>',
    "website": f'<g {LINE}><circle cx="12" cy="12" r="9.500"/><path d="M2.500 12h19M12 2.500c5.500 5.500 5.500 13.500 0 19c-5.500-5.500-5.500-13.500 0-19"/></g>',
    "report": f'<path {LINE} d="M3 4h18v13H11l-4.500 4V17H3zM12 7.500v4M12 14v.01"/>',
    "zip": f'<path {LINE} d="M12 3v12m0 0 5-5m-5 5-5-5M5 21h14"/>',
    "version": f'<path {LINE} d="M12.500 3H4v8.500l9 9 8.500-8.500zM8 7.500v.01"/>',
    "license": f'<path {LINE} d="m8 7-5 5 5 5M16 7l5 5-5 5"/>',
}


def make_buttons():
    """The systems have the signs that the website has for them."""
    c = colors()
    signs = (ROOT / "site/src/components/Icons.tsx").read_text("utf8")
    for system in ("Mac", "Linux"):
        found = re.search(rf"{system}\w*(?: = |: )[^\n]*?d=\"([^\"]+)\"", signs)
        ICONS[system.lower()] = f'<path fill="{{0}}" d="{found[1]}"/>'
    found = re.search(r'DiscordIcon = .*?d="([^"]+)"', signs, re.S)
    ICONS["discord"] = f'<path fill="{{0}}" d="{found[1]}"/>'
    README.mkdir(parents=True, exist_ok=True)
    strong = {"windows": ("windows", "Windows"), "mac": ("mac", "Mac"), "linux": ("linux", "Linux")}
    pale = {"website": ("website", "Website"), "windows-x64": ("windows", "Most PCs (x64)"), "windows-arm64": ("windows", "Arm64"), "windows-portable": ("zip", "Portable ZIP"), "mac-arm64": ("mac", "Apple silicon"),
            "mac-x64": ("mac", "Intel"), "linux-x64": ("linux", "Most computers (x64)"), "linux-arm64": ("linux", "Arm64"), "report": ("report", "Report a problem"),
            "discord": ("discord", "Join the Discord"), "kofi": (None, "Ko-fi"), "paypal": (None, "PayPal")}
    for kind, ground, ink in ((strong, c["solid"], "#fff"), (pale, c["tint"], c["solid"])):
        for name, (icon, text) in kind.items():
            end, shapes = letters(text, 54, 30.6, 19, "Medium")
            if icon:
                sign = f'<svg x="22" y="13" width="22" height="22" viewBox="0 0 24 24">{ICONS[icon].format(ink)}</svg>'
            else:
                brand = next((ROOT / "site/public/assets/site").glob(f"brand-{name}.*"))
                kind_of = "image/svg+xml" if brand.suffix == ".svg" else "image/png"
                sign = f'<image x="18" y="10" width="28" height="28" href="data:{kind_of};base64,{__import__("base64").b64encode(brand.read_bytes()).decode()}"/>'
            write_svg(name, round(end + 22), 48, 12, ground, sign + f'<path fill="{ink}" d="{shapes}"/>', text)
    version = re.search(r"<Version>(.+?)</Version>", (ROOT / "Directory.Build.props").read_text("utf8"))[1]
    for icon, text in (("version", "v" + version), ("license", "GPL-3.0")):
        end, shapes = letters(text, 39, 22.3, 15, "Medium")
        write_svg(icon, round(end + 14), 34, 8, c["tint"], f'<g transform="translate(14 8.500) scale(.708)">{ICONS[icon].format(c["solid"])}</g><path fill="{c["solid"]}" d="{shapes}"/>', text)


def write_svg(name, width, height, round_by, ground, inside, text):
    (README / f"{name}.svg").write_text(f'<svg xmlns="http://www.w3.org/2000/svg" width="{width}" height="{height}" viewBox="0 0 {width} {height}" role="img" aria-label="{text}"><title>{text}</title>'
                                        f'<rect width="{width}" height="{height}" rx="{round_by}" fill="{ground}"/>{inside}</svg>\n', "utf8", newline="\n")


def place():
    make_buttons()
    order = {name for features in NAMES.values() for name in features}
    told = (ROOT / "README.md").read_text("utf8")
    with browser() as playwright:
        chrome = playwright.chromium.launch()
        page = chrome.new_page()
        for name, parts in scenes().items():
            assert name in order, name
            image = draw(page, parts, W, H)
            save(image, ROOT / "site/public/pictures" / f"{name}.webp")
            if f"features/{name}.webp" in told:
                save(image.resize((600, 400), 1), README / "features" / f"{name}.webp", 86)
        three = draw(chrome.new_page(device_scale_factor=1.5), all_three(), 1600, 827)
        save(three.crop((0, 0, 2400, 1240)), ROOT / "site/public/assets/site/all-three.webp", most=170_000)
        save(three.resize((1600, 827), 1), README / "all-three.webp")
        save(draw(page, banner(), 1920, 720), README / "banner.webp", 90)
        draw(page, social(), 1280, 640).save(ROOT / "site/public/assets/site/social.png", optimize=True)
        tour(page)
        chrome.close()


if __name__ == "__main__":
    WORK.mkdir(parents=True, exist_ok=True)
    what, rest = (sys.argv[1:2] or ["place"])[0], sys.argv[2:]
    if what == "shots":
        make_files()
        systems = [part for part in rest if part in ("windows", "others")]
        sys.exit(take_shots(systems, [part for part in rest if part not in systems]))
    place()
