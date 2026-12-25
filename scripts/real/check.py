"""Files that other programs made go through changing text and exporting, and other programs look at what comes out.

    python scripts/real/check.py ODDPDFS FOLDER      needs qpdf, mutool, pdftotext, and pdftoppm

One word is changed at a time. Afterwards the new word has to be there and the old one not, every other word has to be the
same, and the page may look different only in the lines that were changed. Every third new text is so long that the words
behind it have to go on in the next lines. Then nothing may lie over something else. The numbers are for docs-internal/REAL-FILES.md.
"""
import collections
import json
import random
import re
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image, ImageChops

ODD, FOLDER = sys.argv[1], Path(sys.argv[2])
WORK = Path(tempfile.mkdtemp())
MOST = 12  # words of each file


def run(*command):
    return subprocess.run([str(part) for part in command], capture_output=True, text=True, encoding="utf8", errors="replace", timeout=120)


def words(path):
    """Each word with its place on its page."""
    pages, now = [], None
    for line in run("pdftotext", "-bbox", path, "-").stdout.splitlines():
        if "<page " in line:
            now = []
            pages.append(now)
        elif found := re.search(r'xMin="([\d.-]+)" yMin="([\d.-]+)" xMax="([\d.-]+)" yMax="([\d.-]+)">(.*)</word>', line):
            now.append((found[5].replace("&amp;", "&").replace("&lt;", "<").replace("&gt;", ">").replace("&quot;", '"'), *map(float, found.groups()[:4])))
    return pages


def look(path, page):
    run("pdftoppm", "-r", 72, "-f", page + 1, "-l", page + 1, "-png", path, WORK / "look")
    shown = next(WORK.glob("look*.png"))
    image = Image.open(shown).convert("L")
    image.load()
    shown.unlink()
    return image


def changes(path, result):
    pages = words(path)
    count = collections.Counter(word for page in pages for word, *_ in page)
    random.seed(path.name)
    may = [(i, word, box) for i, page in enumerate(pages[:20]) for word, *box in page if re.fullmatch(r"[^\W\d_]{4,12}", word) and count[word] == 1]
    random.shuffle(may)
    for number, (page, word, box) in enumerate(may[:MOST]):
        # Half of the new words need letters that may not be in the font of the file.
        long = number % 3 == 2
        new = "".join(random.sample(word.lower(), len(word))) if number % 2 else "Quartz"
        if new == word or count[new]:
            continue
        if long:
            new = f"{word} and also some more words"
        out = WORK / "out.pdf"
        out.unlink(missing_ok=True)
        done = run(ODD, "change-text", path, "--find", word, "--with", new, "--whole-words", "--exact", "-o", out, "--yes", "--json")
        if done.returncode or not out.exists():
            result["refused"].append((done.stderr.strip() or done.stdout.strip()).splitlines()[-1][:160] if done.stderr.strip() or done.stdout.strip() else f"code {done.returncode}")
            continue
        wrong = []
        if (check := run("qpdf", "--check", out)).returncode:
            wrong.append("qpdf: " + check.stderr[-200:])
        after = words(out)
        if long:
            result["long"] += 1
            full = "longer than the room" in done.stderr + done.stdout
            # What runs over the edge of the paper is not read any more, and somebody was told.
            if not full and together(after[page]) != together(pages[page]) + collections.Counter("andalsosomemorewords"):
                wrong.append(f"other letters are different too: gone {together(pages[page]) - together(after[page])}, came {together(after[page]) - together(pages[page])}")
            if len(over(after[page])) > len(over(pages[page])) and not full:
                wrong.append(f"words lie over each other: {over(after[page])[:4]}")
            result["full"] += full
            place = ImageChops.difference(look(path, page), look(out, page)).point(lambda v: 255 if v > 40 else 0).getbbox()
            if place and place[1] < box[1] - 5:
                wrong.append(f"something above is different at {place}, and the word is at {[round(v) for v in box]}")
            if wrong:
                result["wrong"].append(f"{word}, long: " + "; ".join(wrong)[:400])
            else:
                result["right"] += 1
            continue
        now = collections.Counter(word for page in after for word, *_ in page)
        gone, came = count - now, now - count
        # Two words that touch are one word for pdftotext, which is right when a word became longer.
        letters = lambda bag: collections.Counter("".join(bag))
        if letters(gone.elements()) + letters([new]) != letters(came.elements()) + letters([word]):
            wrong.append(f"other words are different too: gone {dict(gone)}, came {dict(came)}")
        if not any(new in other for other in came):
            wrong.append(f"{word} should be {new}, and there is {dict(came)}, gone {dict(gone)}")
        if word in now:
            wrong.append(f"{word} is still there")
        for other in range(min(len(pages), 20)):
            if other not in (page, page - 1, page + 1):
                continue
            before_look, after_look = look(path, other), look(out, other)
            if before_look.size != after_look.size:
                wrong.append("the page has another size")
                continue
            place = ImageChops.difference(before_look, after_look).point(lambda v: 255 if v > 40 else 0).getbbox()
            if place and (other != page or place[1] < box[1] - 5 or place[3] > box[3] + 5 and len(over(after[page])) > len(over(pages[page]))):
                wrong.append(f"page {other + 1} looks different at {place}, and the word is at {[round(v) for v in box]}")
        if wrong:
            result["wrong"].append(f"{word} > {new}: " + "; ".join(wrong)[:400])
        else:
            result["right"] += 1


def over(page):
    """Words that lie over each other."""
    found = []
    for i, (word, left, top, right, bottom) in enumerate(page):
        for other, l, t, r, b in page[i + 1:]:
            wide, high = min(right, r) - max(left, l), min(bottom, b) - max(top, t)
            if wide > 1.5 and high > 0.45 * min(bottom - top, b - t):
                found.append((word, other))
    return found


def together(page):
    """The letters of a page, without the hyphens that only cut words."""
    return collections.Counter("".join(word for word, *_ in page).replace("-", "").replace("\u00ad", "").replace("ﬀ", "ff").replace("ﬁ", "fi").replace("ﬂ", "fl").replace("ﬃ", "ffi"))


def exports(path, result):
    everything = collections.Counter(re.findall(r"\w{3,}", " ".join(word for page in words(path) for word, *_ in page).lower()))
    for kind, ending in (("text", "txt"), ("markdown", "md"), ("word", "docx")):
        out = WORK / f"out.{ending}"
        out.unlink(missing_ok=True)
        done = run(ODD, "export", path, "--as", kind, "--keep-headers", "-o", out, "--yes")
        if done.returncode or not out.exists():
            result["export"][kind] = "no: " + done.stderr.strip()[-120:]
            continue
        if kind == "word":
            import zipfile
            text = re.sub(r"<w:(p|tab|br|tc)\b[^>]*>", " ", zipfile.ZipFile(out).read("word/document.xml").decode("utf8"))
            text = re.sub(r"<[^>]+>", "", text)
        else:
            text = out.read_text("utf8")
        there = collections.Counter(re.findall(r"\w{3,}", text.lower()))
        total = sum(everything.values())
        result["export"][kind] = round(100 * (1 - sum((everything - there).values()) / total), 1) if total else 100.0


bad = 0
print("| File | Changed right | Refused | Wrong | Words in text | in Markdown | in Word |\n|---|---|---|---|---|---|---|")
notes = []
for path in sorted(FOLDER.glob("*.pdf")):
    result = {"right": 0, "refused": [], "wrong": [], "export": {}, "long": 0, "full": 0}
    try:
        changes(path, result)
        exports(path, result)
    except Exception as problem:  # the others are still worth a look
        result["wrong"].append(f"{type(problem).__name__}: {problem}")
    e = result["export"]
    print(f"| {path.name} | {result['right']} | {len(result['refused'])} | {len(result['wrong'])} | " + " | ".join(str(e.get(kind)) for kind in ("text", "markdown", "word")) + " |", flush=True)
    notes.append(f"{path.name}: {result['long']} long ones, and {result['full']} of them had no room")
    notes += [f"{path.name}: refused: {text}" for text in sorted(set(result["refused"]))] + [f"{path.name}: WRONG: {text}" for text in result["wrong"]]
    bad += len(result["wrong"])
print("\n" + "\n".join(notes))
sys.exit(1 if bad else 0)
