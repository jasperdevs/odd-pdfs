"""Makes samples/Garden guide.pdf: the file in our pictures, and one to try the app with.

Everything in it is made up here, so it can be shown anywhere. Needs reportlab.
"""
import math
import random
import sys
from pathlib import Path

from reportlab.lib.colors import HexColor, white
from reportlab.lib.pagesizes import A4
from reportlab.lib.utils import simpleSplit
from reportlab.pdfgen import canvas

W, H = A4
INK, SOFT, GREEN, LEAF, SAND, SUN = (HexColor(c) for c in ("#1D2B24", "#5B6B62", "#2F6B4F", "#7FB38A", "#F4EFE4", "#E8B04A"))
random.seed(4)


def leaf(c, x, y, size, angle, color):
    c.saveState()
    c.translate(x, y)
    c.rotate(angle)
    c.setFillColor(color)
    p = c.beginPath()
    p.moveTo(0, 0)
    p.curveTo(size * .1, size * .55, size * .6, size * .55, size, 0)
    p.curveTo(size * .6, -size * .55, size * .1, -size * .55, 0, 0)
    c.drawPath(p, stroke=0, fill=1)
    c.setStrokeColor(white)
    c.setLineWidth(size * .02)
    c.line(size * .08, 0, size * .85, 0)
    c.restoreState()


def plant(c, x, y, height, color):
    c.setStrokeColor(color)
    c.setLineWidth(height * .02)
    c.line(x, y, x, y + height)
    for i in range(5):
        at = y + height * (.25 + i * .16)
        size = height * (.36 - i * .045)
        leaf(c, x, at, size, 28, color)
        leaf(c, x, at, size, 152, color)


def paragraph(c, text, x, y, width, size=11, leading=17, color=INK, font="Helvetica"):
    c.setFillColor(color)
    c.setFont(font, size)
    for line in simpleSplit(text, font, size, width):
        c.drawString(x, y, line)
        y -= leading
    return y


def head(c, number, title, key):
    c.bookmarkPage(key)
    c.addOutlineEntry(title, key, 0)
    c.setFillColor(GREEN)
    c.setFont("Helvetica-Bold", 26)
    c.drawString(64, H - 96, title)
    c.setFillColor(SOFT)
    c.setFont("Helvetica", 9)
    c.drawString(64, 36, "A small garden guide")
    c.drawRightString(W - 64, 36, str(number))


def main(target):
    c = canvas.Canvas(str(target), pagesize=A4, invariant=1)
    c.setTitle("A small garden guide")
    c.setAuthor("OddPDFs")
    c.setSubject("Sample file")
    c.setCreator("scripts/make-sample.py")

    c.bookmarkPage("cover")
    c.addOutlineEntry("Cover", "cover", 0)
    c.setFillColor(SAND)
    c.rect(0, 0, W, H, stroke=0, fill=1)
    c.setFillColor(SUN)
    c.circle(W * .72, H * .62, 92, stroke=0, fill=1)
    c.setFillColor(GREEN)
    p = c.beginPath()
    p.moveTo(0, 0)
    p.lineTo(0, 190)
    p.curveTo(W * .3, 250, W * .6, 130, W, 210)
    p.lineTo(W, 0)
    c.drawPath(p, stroke=0, fill=1)
    plant(c, W * .3, 185, 330, LEAF)
    plant(c, W * .58, 165, 220, HexColor("#4E8F68"))
    c.setFillColor(INK)
    c.setFont("Helvetica-Bold", 44)
    c.drawString(64, H - 120, "A small")
    c.drawString(64, H - 168, "garden guide")
    c.setFont("Helvetica", 14)
    c.drawString(64, H - 200, "What to plant, when to water, what to leave alone")
    c.showPage()

    head(c, 2, "What is in here", "contents")
    y = H - 140
    for name, page, key in (("The first bed", 3, "bed"), ("Water", 4, "water"), ("The year", 5, "year"), ("Order seeds", 6, "order")):
        c.setFillColor(INK)
        c.setFont("Helvetica", 13)
        c.drawString(64, y, name)
        c.drawRightString(W - 64, y, str(page))
        c.setStrokeColor(HexColor("#D8D3C6"))
        c.line(64, y - 8, W - 64, y - 8)
        c.linkRect("", key, (64, y - 8, W - 64, y + 16), relative=0, thickness=0)
        y -= 34
    y -= 10
    paragraph(c, "This guide is for a garden that fits between a wall and a path. Nothing in it takes longer than an evening, and most of it can wait until the weekend.", 64, y, W - 128)
    c.linkURL("https://jasperdevs.github.io/odd-pdfs/", (64, 60, 260, 76), relative=0)
    c.setFillColor(GREEN)
    c.setFont("Helvetica", 11)
    c.drawString(64, 64, "jasperdevs.github.io/odd-pdfs")
    c.showPage()

    head(c, 3, "The first bed", "bed")
    y = paragraph(c, "Start small. A bed as wide as your arm is long can be weeded without stepping on it, and that matters more than the soil you buy for it.", 64, H - 130, W - 128)
    y = paragraph(c, "Mark it with string, take off the grass, and loosen the ground one spade deep. Leave the worms where they are.", 64, y - 10, W - 128)
    c.setFillColor(SAND)
    c.roundRect(64, y - 270, W - 128, 250, 10, stroke=0, fill=1)
    for i, tall in enumerate((120, 170, 90, 150, 110, 180, 100)):
        plant(c, 110 + i * 62, y - 240, tall, (GREEN, LEAF, HexColor("#4E8F68"))[i % 3])
    y -= 300
    c.setFillColor(INK)
    c.setFont("Helvetica-Bold", 13)
    c.drawString(64, y, "What grows without much help")
    y -= 24
    for text in ("Chives, which come back every spring", "Runner beans, along the wall", "Marigolds between everything else", "Lettuce, a few seeds every second week"):
        c.setFillColor(GREEN)
        c.circle(69, y + 4, 2.5, stroke=0, fill=1)
        paragraph(c, text, 82, y, W - 146)
        y -= 21
    c.showPage()

    head(c, 4, "Water", "water")
    y = paragraph(c, "Water early, water seldom, and water the ground instead of the leaves. A finger in the soil knows more than a plan: dry down to the second knuckle means it is time.", 64, H - 130, W - 128)
    c.setFillColor(INK)
    c.setFont("Helvetica-Bold", 13)
    c.drawString(64, y - 24, "Liters a week for one square meter")
    base, left = y - 250, 90
    months = (("Apr", 6), ("May", 10), ("Jun", 16), ("Jul", 21), ("Aug", 19), ("Sep", 9))
    for step in range(0, 25, 5):
        c.setStrokeColor(HexColor("#E3DFD3"))
        c.line(left, base + step * 8, W - 64, base + step * 8)
        c.setFillColor(SOFT)
        c.setFont("Helvetica", 9)
        c.drawRightString(left - 8, base + step * 8 - 3, str(step))
    for i, (name, liters) in enumerate(months):
        x = left + 22 + i * 68
        c.setFillColor(GREEN if liters > 15 else LEAF)
        c.roundRect(x, base, 40, liters * 8, 3, stroke=0, fill=1)
        c.setFillColor(SOFT)
        c.drawCentredString(x + 20, base - 16, name)
    paragraph(c, "Rain counts too. A jar on a post shows how much there was.", 64, base - 50, W - 128)
    c.showPage()

    head(c, 5, "The year", "year")
    y = H - 140
    for name, text in (("March", "Clean the tools. Sow lettuce under glass."), ("April", "Beans go in once the nights stay mild."), ("June", "Pick often, it makes more come."),
                       ("August", "Collect seeds on a dry day and write names on the bags."), ("October", "Leave the leaves under the hedge. Somebody lives there."), ("January", "Look at the garden from the window and do nothing.")):
        c.setFillColor(SAND)
        c.roundRect(64, y - 40, W - 128, 56, 8, stroke=0, fill=1)
        c.setFillColor(GREEN)
        c.setFont("Helvetica-Bold", 12)
        c.drawString(80, y - 8, name)
        paragraph(c, text, 170, y - 8, W - 250)
        y -= 68
    c.showPage()

    head(c, 6, "Order seeds", "order")
    paragraph(c, "Fill this in here, sign it and send it back.", 64, H - 130, W - 128)
    form = c.acroForm
    y = H - 190
    for label, name, value in (("Name", "name", ""), ("Street", "street", ""), ("Town", "town", "")):
        c.setFillColor(SOFT)
        c.setFont("Helvetica", 10)
        c.drawString(64, y + 30, label)
        form.textfield(name=name, tooltip=label, value=value, x=64, y=y, width=W - 128, height=24, borderWidth=1, borderColor=HexColor("#CFC9BA"), fillColor=white, textColor=INK, fontSize=11, forceBorder=True)
        y -= 62
    c.setFillColor(INK)
    c.setFont("Helvetica-Bold", 12)
    c.drawString(64, y + 18, "Please send me")
    for label, name in (("Chives", "chives"), ("Runner beans", "beans"), ("Marigolds", "marigolds"), ("Lettuce", "lettuce")):
        form.checkbox(name=name, tooltip=label, x=64, y=y - 10, size=16, borderWidth=1, borderColor=HexColor("#CFC9BA"), fillColor=white, textColor=GREEN, buttonStyle="check", forceBorder=True)
        paragraph(c, label, 90, y - 6, 300)
        y -= 28
    c.setStrokeColor(SOFT)
    c.line(64, 150, 300, 150)
    c.setFillColor(SOFT)
    c.setFont("Helvetica", 10)
    c.drawString(64, 134, "Signature")
    c.showPage()
    c.save()


if __name__ == "__main__":
    main(Path(sys.argv[1]) if len(sys.argv) > 1 else Path(__file__).parent.parent / "samples" / "Garden guide.pdf")
