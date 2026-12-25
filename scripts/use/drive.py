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


def find(name, depth=14, in_menu=False):
    # "Pages" is a button beside the pages too.
    for kind in (ui.MenuItemControl,) if in_menu else (ui.ButtonControl, ui.MenuItemControl, ui.TabItemControl, ui.CheckBoxControl, ui.EditControl, ui.ComboBoxControl):
        for root in (window(), ui.GetRootControl()):
            # What is hidden is listed too, without a place.
            found = kind(searchFromControl=root, searchDepth=depth, Name=name, Compare=lambda control, _: control.BoundingRectangle.width() > 0)
            if found.Exists(0.3, 0.1):
                return found
    raise LookupError(name)


def hit(name, in_menu=False):
    box = find(name, in_menu=in_menu).BoundingRectangle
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
    pull = film("scroll-bar", lambda: drag(WIDTH - 1, HEIGHT * 110 // 900, WIDTH - 1, HEIGHT * 80 // 100, 40), 1)
    end_ = film("jump-end", lambda: press(CTRL, 0x23), 0.8)
    times["paper"] = {name: max(blank(frames)[1:] or [0]) for name, frames in (("slow", slow), ("fast", fast), ("page down", long), ("bar", pull), ("end", end_))}
    end()


@scene
def zoom():
    start(FILES / "Trip to Lisbon.pdf")
    time.sleep(2)
    click(*MIDDLE)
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
    click(*MIDDLE)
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
    for way in (("More", "Make smaller..."), ("More", "Password..."), ("More", "Pages", "Split..."), ("More", "Merge with other files..."), ("More", "Pages", "Several pages on a sheet..."),
                ("More", "Export", "Save pages as pictures..."), ("More", "Export", "Word document..."), ("More", "Print..."), ("More", "About this file"), ("More", "Keyboard shortcuts"), ("More", "Settings"),
                ("Add", "Stamp..."), ("Add", "Page numbers..."), ("Add", "Header and footer..."), ("Add", "Watermark..."), ("Add", "Chapter...")):
        name = way[-1].strip(".").lower().replace(" ", "-")
        for at, step in enumerate(way[:-1]):
            hit(step, in_menu=at > 0)
            time.sleep(0.4)
        film("dialog-" + name, lambda: hit(way[-1], in_menu=True), 1.4)
        film("close-" + name, lambda: press(ESC), 0.5)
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
    # What was drawn is chosen, and gets another look.
    hit("Shapes")
    drag(x - 220, y + 20, x + 60, y + 90)
    hit("Select")
    film("shape-chosen", lambda: click(x - 220, y + 50), 0.6)
    film("shape-larger", lambda: drag(x + 60, y + 90, x + 160, y + 160), 0.6)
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


@scene
def keyboard():
    """No mouse at all: open, look around, search, mark up, a menu, a dialog, and back."""
    start(FILES / "Rental agreement.pdf")
    time.sleep(2)
    film("keys-tab", lambda: [press(TAB, wait=0.12) for _ in range(14)], 0.4)
    seen = []
    for _ in range(40):
        press(TAB, wait=0.04)
        now = ui.GetFocusedControl()
        seen.append(f"{now.ControlTypeName[:-7]}: {now.Name}")
    (OUT / "keys-tab.txt").write_text("\n".join(seen), "utf-8")
    press(ESC)
    film("keys-menu", lambda: [press(SHIFT, 0x79), time.sleep(0.4), *[press(0x28, wait=0.1) for _ in range(4)]], 0.4)
    press(ESC)
    film("keys-password", lambda: [press(CTRL, 0x44), time.sleep(0.8), *[press(TAB, wait=0.12) for _ in range(5)]], 0.4)
    press(ESC)
    film("keys-page", lambda: [press(CTRL, 0x47), time.sleep(0.2), write("3"), press(ENTER)], 0.8)
    film("keys-full-screen", lambda: [press(0x7A), time.sleep(1), press(0x27, wait=0.4), press(0x27, wait=0.4), press(ESC)], 1)
    film("keys-chapter", lambda: [press(CTRL, 0x42), time.sleep(0.6), write("Here"), press(ENTER)], 0.8)
    end()


@scene
def quick():
    """Somebody in a hurry: clicks before anything is ready, twice where once is enough, and Escape in between."""
    start(FILES / "long.pdf")
    film("quick-begin", lambda: [press(CTRL, 0x46), write("har"), press(ESC), wheel(-20, 0.01), press(CTRL, 0x23), press(CTRL, 0x24)], 2)
    film("quick-arrange", lambda: [hit("Arrange pages"), hit("Arrange pages"), hit("Arrange pages")], 1.5)
    press(ESC)
    x, y = MIDDLE
    film("quick-clicks", lambda: [click(x + i * 17 % 90, y - i * 23 % 120, double=i % 3 == 0) for i in range(24)], 1)
    film("quick-tools", lambda: [press(code, wait=0.02) for code in (0x48, 0x56, 0x48, 0x56, ESC, ESC)], 0.5)
    film("quick-more", lambda: [hit("More"), press(ESC), hit("More"), press(ESC), hit("More")], 0.8)
    press(ESC)
    film("quick-tabs", lambda: [[press(CTRL, 0x57), press(CTRL, SHIFT, 0x54)] for _ in range(6)], 2)
    end()


@scene
def cancel():
    """Something long is stopped halfway, and the file is as it was."""
    before = (FILES / "long.pdf").stat()
    start(FILES / "long.pdf")
    time.sleep(3)
    hit("More")
    time.sleep(0.4)
    hit("Export")
    time.sleep(0.4)
    hit("Text...")
    time.sleep(1)
    film("cancel-dialog", lambda: press(ESC), 0.6)
    hit("More")
    time.sleep(0.4)
    hit("Make smaller...")
    film("cancel-smaller", lambda: [time.sleep(1.5), press(ESC)], 1.5)
    film("cancel-search", lambda: [press(CTRL, 0x46), time.sleep(0.2), write("the"), time.sleep(0.6), press(ESC)], 1)
    film("cancel-close", lambda: press(CTRL, 0x57), 1.5)
    after = (FILES / "long.pdf").stat()
    times["cancel-file"] = {"same": before.st_mtime == after.st_mtime and before.st_size == after.st_size}
    end()


def set_scale(steps):
    """0 is 100 %, 2 is 150 %, 4 is 200 %, as in the settings of Windows. It counts for programs that start after this."""
    paths, modes = wintypes.UINT(), wintypes.UINT()
    user32.GetDisplayConfigBufferSizes(2, ctypes.byref(paths), ctypes.byref(modes))
    path, mode = ctypes.create_string_buffer(72 * paths.value), ctypes.create_string_buffer(64 * modes.value)
    user32.QueryDisplayConfig(2, ctypes.byref(paths), path, ctypes.byref(modes), mode, None)
    ask = ctypes.create_string_buffer((-4).to_bytes(4, "little", signed=True) + (24).to_bytes(4, "little") + path.raw[:12] + steps.to_bytes(4, "little", signed=True), 24)
    code = user32.DisplayConfigSetDeviceInfo(ask)
    time.sleep(3)
    return code


def look_around(name):
    x, y = MIDDLE
    start(FILES / "Rental agreement.pdf")
    time.sleep(2.5)
    dpi = user32.GetDpiForWindow(window().NativeWindowHandle)
    film(f"{name}-open", lambda: move(x, y), 0.5)
    film(f"{name}-more", lambda: hit("More"), 0.8)
    press(ESC)
    hit("Highlight")
    film(f"{name}-mark", lambda: drag(x - 220, y - 60, x + 60, y - 40), 0.8)
    press(ESC)
    press(ESC)
    for entry in ("Settings", "Make smaller...", "About this file"):
        hit("More")
        time.sleep(0.5)
        if entry == "Make smaller...":
            # At these sizes the window is low, and its menu shorter.
            hit("Whole file")
            time.sleep(0.5)
        film(f"{name}-{entry.strip('.').lower().replace(' ', '-')}", lambda: hit(entry), 2)
        press(ESC)
        time.sleep(0.5)
    end()
    return dpi


@scene
def scales():
    try:
        for steps, name in ((2, "150"), (4, "200")):
            code = set_scale(steps)
            times[f"scale-{name}"] = {"answer": code, "dpi": look_around(f"scale-{name}")}
    finally:
        end()
        set_scale(0)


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
# With a scene that broke off, somebody would think that everything was tried.
sys.exit(any(OUT.glob("*-problem.txt")))
