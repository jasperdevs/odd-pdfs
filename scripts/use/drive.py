"""Uses the real app on a real screen like a person would, and keeps every picture in which something changed.

    python scripts/use/drive.py <OddPDFs.exe> <folder with files> <folder for the results> [scene ...]

It moves the mouse and presses keys, so it only runs on the machines of GitHub, in use.yml. One scene is one sheet with
the pictures in a row and the milliseconds since the hand did something. times.json has the longest wait of each.
"""
import ctypes, json, os, pathlib, subprocess, sys, threading, time, traceback
from ctypes import wintypes

if os.environ.get("GITHUB_ACTIONS") != "true":
    sys.exit("This moves the mouse, so it only runs on GitHub.")

import uiautomation as ui  # noqa: E402
from PIL import Image, ImageDraw, ImageChops  # noqa: E402

APP, FILES, OUT = (pathlib.Path(argument).resolve() for argument in sys.argv[1:4])
ONLY = sys.argv[4:]
OUT.mkdir(parents=True, exist_ok=True)
user32, gdi = ctypes.WinDLL("user32"), ctypes.WinDLL("gdi32")
user32.SetProcessDPIAware()
ui.SetGlobalSearchTimeout(4)
for library, names in ((user32, ("GetDC",)), (gdi, ("CreateCompatibleDC", "CreateDIBSection", "SelectObject"))):
    for name in names:
        getattr(library, name).restype = ctypes.c_void_p
WIDTH, HEIGHT = user32.GetSystemMetrics(0), user32.GetSystemMetrics(1)


class Header(ctypes.Structure):
    _fields_ = [("size", wintypes.DWORD), ("width", wintypes.LONG), ("height", wintypes.LONG), ("planes", wintypes.WORD), ("bits", wintypes.WORD), ("rest", wintypes.DWORD * 6)]


class Camera:
    """Every picture of the screen that is not the same as the one before it, with its time."""

    def __init__(self):
        self.screen = ctypes.c_void_p(user32.GetDC(None))
        self.memory = ctypes.c_void_p(gdi.CreateCompatibleDC(self.screen))
        self.bits = ctypes.c_void_p()
        header = Header(ctypes.sizeof(Header), WIDTH, -HEIGHT, 1, 32)
        gdi.SelectObject(self.memory, ctypes.c_void_p(gdi.CreateDIBSection(self.screen, ctypes.byref(header), 0, ctypes.byref(self.bits), None, 0)))

    def look(self):
        gdi.BitBlt(self.memory, 0, 0, WIDTH, HEIGHT, self.screen, 0, 0, 0x00CC0020)
        gdi.GdiFlush()
        return ctypes.string_at(self.bits, WIDTH * HEIGHT * 4)

    def film(self, act, after=1.0, most=90):
        frames, stop = [], threading.Event()
        begin = time.perf_counter()

        def run():
            last = None
            while not stop.is_set():
                now, at = self.look(), (time.perf_counter() - begin) * 1000
                if now != last and len(frames) < most:
                    frames.append((at, now))
                    last = now
                time.sleep(0.004)
        thread = threading.Thread(target=run)
        thread.start()
        time.sleep(0.05)
        try:
            act()
            time.sleep(after)
        finally:
            stop.set()
            thread.join()
        return [(at, Image.frombuffer("RGB", (WIDTH, HEIGHT), data, "raw", "BGRX", 0, 1)) for at, data in frames]


camera, times = Camera(), {}


def sheet(name, frames, across=5, size=480):
    if not frames:
        return
    if len(frames) > 30:
        frames = [frames[round(i * (len(frames) - 1) / 29)] for i in range(30)]
    high = size * HEIGHT // WIDTH + 18
    rows = (len(frames) + across - 1) // across
    out = Image.new("RGB", (across * (size + 6), rows * (high + 6)), (120, 90, 160))
    pen = ImageDraw.Draw(out)
    for i, (at, picture) in enumerate(frames):
        x, y = i % across * (size + 6), i // across * (high + 6)
        out.paste(picture.resize((size, high - 18), Image.LANCZOS), (x, y + 18))
        pen.text((x + 4, y + 3), f"{at:.0f} ms", fill="white")
    out.save(OUT / f"{name}.jpg", quality=88)


# Hands

def key(code, up=False):
    user32.keybd_event(code, user32.MapVirtualKeyW(code, 0), (2 if up else 0) | (1 if code in (0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28, 0x2E) else 0), 0)


CTRL, SHIFT, ENTER, ESC, TAB = 0x11, 0x10, 0x0D, 0x1B, 0x09


def press(*codes, wait=0.03):
    for code in codes:
        key(code)
    for code in reversed(codes):
        key(code, True)
    time.sleep(wait)


def write(text):
    for letter in text:
        code = user32.VkKeyScanW(ord(letter))
        press(*([SHIFT] if code >> 8 & 1 else []), code & 255)


def move(x, y, steps=12):
    point = wintypes.POINT()
    user32.GetCursorPos(ctypes.byref(point))
    for i in range(1, steps + 1):
        user32.SetCursorPos(int(point.x + (x - point.x) * i / steps), int(point.y + (y - point.y) * i / steps))
        time.sleep(0.008)


def click(x, y, double=False, right=False):
    move(x, y)
    for _ in range(2 if double else 1):
        user32.mouse_event(8 if right else 2, 0, 0, 0, 0)
        user32.mouse_event(16 if right else 4, 0, 0, 0, 0)
        time.sleep(0.04)


def drag(x, y, to_x, to_y, steps=25):
    move(x, y)
    user32.mouse_event(2, 0, 0, 0, 0)
    time.sleep(0.05)
    move(to_x, to_y, steps)
    time.sleep(0.05)
    user32.mouse_event(4, 0, 0, 0, 0)


def wheel(notches, pause=0.03, control=False):
    if control:
        key(CTRL)
    for _ in range(abs(notches)):
        user32.mouse_event(0x800, 0, 0, 120 if notches > 0 else -120 & 0xFFFFFFFF, 0)
        time.sleep(pause)
    if control:
        key(CTRL, True)


def window():
    return ui.WindowControl(searchDepth=1, Compare=lambda control, depth: control.ProcessId == app.pid)


def find(name, depth=14):
    for kind in (ui.ButtonControl, ui.MenuItemControl, ui.TabItemControl, ui.CheckBoxControl, ui.EditControl, ui.ComboBoxControl):
        for root in (window(), ui.GetRootControl()):
            found = kind(searchFromControl=root, searchDepth=depth, Name=name)
            if found.Exists(0.3, 0.1):
                return found
    raise LookupError(name)


def hit(name):
    box = find(name).BoundingRectangle
    click((box.left + box.right) // 2, (box.top + box.bottom) // 2)


def names():
    """Everything a screen reader could press, to see what a window offers."""
    seen = []
    for control, _ in ui.WalkControl(window(), maxDepth=14):
        if control.ControlTypeName in ("ButtonControl", "MenuItemControl", "TabItemControl", "CheckBoxControl", "EditControl", "ComboBoxControl"):
            seen.append(f"{control.ControlTypeName[:-7]}: {control.Name}")
    return seen


# The program

app = None


def start(*files, setup=True, size=None, name="data"):
    global app
    data = OUT.parent / name
    if setup:
        data.mkdir(parents=True, exist_ok=True)
        if not (data / "settings.json").exists():
            (data / "settings.json").write_text('{"IsSetUp":true}')
    app = subprocess.Popen([str(APP), "--data", str(data), *map(str, files)])
    for _ in range(200):
        if window().Exists(0.1, 0.05):
            break
    else:
        raise LookupError("the window")
    if size:
        user32.MoveWindow(window().NativeWindowHandle, 0, 0, *size, True)
    else:
        user32.ShowWindow(window().NativeWindowHandle, 3)
    # Windows only lets a program come to the front when a key was pressed.
    press(0x12)
    user32.SetForegroundWindow(window().NativeWindowHandle)


def end():
    global app
    if app:
        app.kill()
        app.wait()
    app = None


SCENES = {}


def scene(act):
    SCENES[act.__name__] = act
    return act


def film(name, act, after=1.0, **more):
    frames = camera.film(act, after, **more)
    sheet(name, frames)
    times[name] = {"pictures": len(frames), "last": round(frames[-1][0]) if frames else 0}
    return frames


MIDDLE = (WIDTH * 6 // 10, HEIGHT * 6 // 10)


def paper(picture):
    """How much of the middle is plain paper: nothing but one light color."""
    part = picture.crop((WIDTH * 45 // 100, HEIGHT * 25 // 100, WIDTH * 75 // 100, HEIGHT * 95 // 100)).convert("L").resize((60, 80))
    rows = [part.crop((0, y, 60, y + 1)).getextrema() for y in range(80)]
    return sum(1 for low, high in rows if high - low < 6 and low > 225) / 80


def blank(frames):
    return [round(paper(picture), 2) for _, picture in frames]


@scene
def first_start():
    film("first-start", lambda: start(setup=False, name="fresh"), 3)
    (OUT / "first-start.txt").write_text("\n".join(names()), "utf-8")
    film("first-start-tab", lambda: [press(TAB, wait=0.15) for _ in range(8)], 0.3)
    end()
    film("start-empty", lambda: start(), 2)
    (OUT / "start-empty.txt").write_text("\n".join(names()), "utf-8")
    end()


@scene
def scroll():
    film("open-long", lambda: start(FILES / "long.pdf"), 3)
    click(*MIDDLE)
    slow = film("scroll-slow", lambda: wheel(-4, 0.25), 0.6)
    fast = film("scroll-fast", lambda: wheel(-40, 0.02), 0.8)
    box = window()
    press(CTRL, 0x24)
    time.sleep(0.5)
    long = film("scroll-pagedown", lambda: [press(0x22, wait=0.08) for _ in range(15)], 0.6)
    right = box.BoundingRectangle.right
    pull = film("scroll-bar", lambda: drag(right - 9, HEIGHT * 20 // 100, right - 9, HEIGHT * 80 // 100, 40), 1)
    end_ = film("jump-end", lambda: press(CTRL, 0x23), 0.8)
    times["paper"] = {name: max(blank(frames)[1:] or [0]) for name, frames in (("slow", slow), ("fast", fast), ("page down", long), ("bar", pull), ("end", end_))}
    end()


@scene
def zoom():
    start(FILES / "Trip to Lisbon.pdf")
    time.sleep(2)
    move(*MIDDLE)
    film("zoom-wheel", lambda: wheel(6, 0.08, control=True), 0.8)
    film("zoom-out", lambda: wheel(-10, 0.05, control=True), 0.8)
    film("zoom-keys", lambda: [press(CTRL, 0xBB, wait=0.15) for _ in range(4)], 0.6)
    film("fit-width", lambda: press(CTRL, 0x32), 0.6)
    film("fit-page", lambda: press(CTRL, 0x30), 0.6)
    film("panel-hide", lambda: press(0x73), 0.6)
    film("panel-show", lambda: press(0x73), 0.8)
    end()


@scene
def search():
    start(FILES / "long.pdf")
    time.sleep(3)
    film("search-open", lambda: press(CTRL, 0x46), 0.8)
    film("search-common", lambda: write("harbor"), 6)
    film("search-next", lambda: [press(ENTER, wait=0.12) for _ in range(10)], 0.6)
    end()


@scene
def windows():
    start(FILES / "Rental agreement.pdf")
    time.sleep(2)
    (OUT / "file-open.txt").write_text("\n".join(names()), "utf-8")
    for name in ("Search", "Arrange pages", "Arrange pages", "Sign", "More"):
        film("press-" + name.lower().replace(" ", "-") + ("-again" if "press-" + name.lower().replace(" ", "-") in times else ""), lambda: hit(name), 0.9)
        if name in ("Sign", "More"):
            press(ESC)
    for name in ("Make smaller...", "Password...", "Split...", "Merge with other files...", "Save pages as pictures...", "Print...", "About this file", "Settings"):
        hit("More")
        time.sleep(0.4)
        film("dialog-" + name.strip(".").lower().replace(" ", "-"), lambda: hit(name), 1.4)
        film("close-" + name.strip(".").lower().replace(" ", "-"), lambda: press(ESC), 0.5)
    end()


@scene
def tools():
    start(FILES / "Rental agreement.pdf")
    time.sleep(2)
    x, y = MIDDLE
    for name in ("Highlight", "Draw", "Write text", "Note", "Shapes", "Black out"):
        hit(name)
        film("tool-" + name.lower().replace(" ", "-"), lambda: drag(x - 220, y - 60, x + 60, y - 40), 0.8)
        if name in ("Write text", "Note"):
            film("tool-" + name.lower().replace(" ", "-") + "-typed", lambda: write("Hello there"), 0.5)
            press(ESC)
        press(ESC)
    film("undo", lambda: [press(CTRL, 0x5A, wait=0.2) for _ in range(5)], 0.4)
    end()


@scene
def sizes():
    for name, size in (("small", (560, 420)), ("narrow", (420, 760)), ("wide", (WIDTH, 460))):
        start(FILES / "Trip to Lisbon.pdf", size=size)
        time.sleep(1.5)
        film("size-" + name, lambda: move(200, 200), 0.6)
        end()


@scene
def tabs():
    start(*[FILES / name for name in ("Trip to Lisbon.pdf", "Bread recipes.pdf", "Report.pdf", "Rental agreement.pdf", "long.pdf")])
    time.sleep(3)
    film("tabs-switch", lambda: [press(CTRL, TAB, wait=0.35) for _ in range(6)], 0.6)
    film("tabs-close", lambda: [press(CTRL, 0x57, wait=0.35) for _ in range(4)], 0.6)
    end()


@scene
def pages():
    start(FILES / "long.pdf")
    time.sleep(3)
    film("grid-long", lambda: hit("Arrange pages"), 2)
    move(*MIDDLE)
    grid = film("grid-scroll", lambda: wheel(-25, 0.03), 1.5)
    end()
    start(FILES / "Report.pdf")
    time.sleep(2)
    hit("Arrange pages")
    time.sleep(1.2)
    film("grid-drag", lambda: drag(WIDTH * 20 // 100, HEIGHT * 35 // 100, WIDTH * 60 // 100, HEIGHT * 35 // 100, 40), 0.8)
    end()


# The console of the runner lies over everything.
for handle in (control.NativeWindowHandle for control in ui.GetRootControl().GetChildren() if control.ClassName in ("ConsoleWindowClass", "CASCADIA_HOSTING_WINDOW_CLASS")):
    user32.ShowWindow(handle, 6)

for name, act in SCENES.items():
    if ONLY and name not in ONLY:
        continue
    try:
        act()
    except Exception:
        (OUT / f"{name}-problem.txt").write_text(traceback.format_exc(), "utf-8")
        traceback.print_exc()
        camera_now = Image.frombuffer("RGB", (WIDTH, HEIGHT), camera.look(), "raw", "BGRX", 0, 1)
        camera_now.save(OUT / f"{name}-problem.jpg")
        end()
(OUT / "times.json").write_text(json.dumps(times, indent=1))
print(json.dumps(times, indent=1))
