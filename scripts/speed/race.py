"""How long OddPDFs and other PDF programs take for the same things, on the same machine, in turns.

    python scripts/speed/race.py <folder from files.py> <OddPDFs.exe> <oddpdfs command> <folder for the results>

It starts programs, presses keys, and watches the screen. So it only runs on the machines of GitHub, in speed.yml.

  open    from starting the program until the first page of long.pdf is on the screen
  end     from pressing End until the last page is there
  find    from pressing Enter until the page with the word is there, which is the last one
  turn    from pressing Page down until the last change on the screen, the middle of 12
  merge   20 files with 2,000 pages put together and saved, without a window
"""
import ctypes, json, os, pathlib, shutil, statistics, subprocess, sys, time
from ctypes import wintypes

if os.environ.get("GITHUB_ACTIONS") != "true":
    sys.exit("This presses keys and starts programs, so it only runs on GitHub.")

from PIL import ImageGrab  # noqa: E402

FILES, ODDPDFS, COMMAND, OUT = (pathlib.Path(argument).resolve() for argument in sys.argv[1:5])
OUT.mkdir(parents=True, exist_ok=True)
LONG = FILES / "long.pdf"
FIRST, LAST = (255, 0, 160), (0, 190, 255)
ROUNDS = 6  # The first one is only for warming up.
user32 = ctypes.windll.user32
user32.SetProcessDPIAware()


# Keys

class Key(ctypes.Structure):
    _fields_ = [("vk", wintypes.WORD), ("scan", wintypes.WORD), ("flags", wintypes.DWORD), ("time", wintypes.DWORD), ("extra", ctypes.c_size_t)]


class Input(ctypes.Structure):
    class Kind(ctypes.Union):
        _fields_ = [("key", Key), ("room", ctypes.c_byte * 32)]
    _anonymous_ = ["kind"]
    _fields_ = [("type", wintypes.DWORD), ("kind", Kind)]


def send(*keys):
    """Pairs of a key and whether it goes up."""
    items = (Input * len(keys))()
    for item, (key, up) in zip(items, keys):
        item.type = 1
        item.key = Key(key, user32.MapVirtualKeyW(key, 0), (2 if up else 0) | (1 if key in (0x21, 0x22, 0x23, 0x24) else 0), 0, 0)
    if user32.SendInput(len(items), items, ctypes.sizeof(Input)) != len(items):
        raise RuntimeError("Windows did not take the keys.")


ENTER, ESCAPE, CONTROL, PAGE_DOWN, END, HOME = 0x0D, 0x1B, 0x11, 0x22, 0x23, 0x24


def press(key, control=False):
    around = [(CONTROL, False)] if control else []
    send(*around, (key, False), (key, True), *[(CONTROL, True)] * control)


def click_middle():
    width, height = user32.GetSystemMetrics(0), user32.GetSystemMetrics(1)
    user32.SetCursorPos(width * 3 // 5, height * 3 // 5)
    user32.mouse_event(2, 0, 0, 0, 0)
    user32.mouse_event(4, 0, 0, 0, 0)
    user32.SetCursorPos(width - 2, height // 2)


# The screen

class Header(ctypes.Structure):
    _fields_ = [("size", wintypes.DWORD), ("width", wintypes.LONG), ("height", wintypes.LONG), ("planes", wintypes.WORD), ("bits", wintypes.WORD), ("rest", wintypes.DWORD * 6)]


class Spot:
    """A small part of the screen, in the middle of the page in every program. All of the screen takes too long."""

    def __init__(self, width=240, height=160):
        gdi, self.gdi = ctypes.WinDLL("gdi32"), None
        for name in ("GetDC",):
            getattr(user32, name).restype = ctypes.c_void_p
        for name in ("CreateCompatibleDC", "CreateDIBSection", "SelectObject"):
            getattr(gdi, name).restype = ctypes.c_void_p
        self.gdi, self.width, self.height = gdi, width, height
        self.left, self.top = user32.GetSystemMetrics(0) * 2 // 5, user32.GetSystemMetrics(1) * 2 // 5
        self.screen = ctypes.c_void_p(user32.GetDC(None))
        self.memory = ctypes.c_void_p(gdi.CreateCompatibleDC(self.screen))
        header, bits = Header(ctypes.sizeof(Header), width, -height, 1, 32), ctypes.c_void_p()
        self.bitmap = ctypes.c_void_p(gdi.CreateDIBSection(self.screen, ctypes.byref(header), 0, ctypes.byref(bits), None, 0))
        gdi.SelectObject(self.memory, self.bitmap)
        self.bits = bits

    def look(self):
        if not self.gdi.BitBlt(self.memory, 0, 0, self.width, self.height, self.screen, self.left, self.top, 0x00CC0020):
            raise RuntimeError("Windows did not show the screen.")
        self.gdi.GdiFlush()
        return ctypes.string_at(self.bits, self.width * self.height * 4)


spot = Spot()


def picture():
    return ImageGrab.grab()


def shows(color):
    seen = spot.look()
    points = range(0, len(seen), 4 * 97)
    near = sum(1 for at in points if all(abs(seen[at + 2 - part] - color[part]) < 40 for part in range(3)))
    return near > len(points) * 0.4


def wait_for(color, since, most=60):
    while time.perf_counter() - since < most:
        if shows(color):
            return (time.perf_counter() - since) * 1000
    return None


def turn_page():
    """From the key until the last change. Nothing for a page that looks the same there as the one before."""
    before = spot.look()
    since = time.perf_counter()
    press(PAGE_DOWN)
    last, now = None, before
    while time.perf_counter() - since < 0.9:
        seen = spot.look()
        if seen != now:
            last, now = (time.perf_counter() - since) * 1000, seen
    return last


# The programs

def first_of(*paths):
    return next((path for path in map(pathlib.Path, map(os.path.expandvars, paths)) if path.exists()), None)


def in_new_profile(name):
    folder = OUT.parent / "profiles" / name
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)
    return folder


def programs():
    yield "OddPDFs", ODDPDFS, [], None
    # The program itself. What Chocolatey puts on the path only starts it.
    sumatra = next(iter(sorted(pathlib.Path(os.environ["ChocolateyInstall"], "lib").glob("sumatrapdf*/**/SumatraPDF*.exe"))), None)
    if sumatra:
        yield "SumatraPDF", sumatra, [], None
    edge = first_of(r"%ProgramFiles(x86)%\Microsoft\Edge\Application\msedge.exe")
    if edge:
        yield "Microsoft Edge", edge, ["--no-first-run", "--no-default-browser-check", "--start-maximized", "--disable-features=msEdgeSidebarV2"], "--user-data-dir="
    firefox = first_of(r"%ProgramFiles%\Mozilla Firefox\firefox.exe")
    if firefox:
        yield "Firefox", firefox, ["-no-remote"], "-profile"


def version_of(path):
    return subprocess.run(["pwsh", "-NoProfile", "-Command", f"(Get-Item '{path}').VersionInfo.ProductVersion"], capture_output=True, text=True).stdout.strip()


def stop(path):
    # First as a person would, or a browser says the next time that it was closed unexpectedly.
    for force in ([], ["/F", "/T"]):
        if subprocess.run(["taskkill", *force, "/IM", path.name], capture_output=True).returncode == 0:
            time.sleep(3)


def maximize():
    window = user32.GetForegroundWindow()
    user32.ShowWindow(window, 3)


def watch_programs():
    found, results = list(programs()), {}
    profiles = {}
    for name, path, _, profile in found:
        results[name] = {"version": version_of(path), "open": [], "end": [], "find": [], "turn": []}
        if profile:
            profiles[name] = in_new_profile(name.replace(" ", ""))
            if name == "Firefox":  # No questions in front of the page.
                (profiles[name] / "user.js").write_text('user_pref("browser.aboutwelcome.enabled", false);\nuser_pref("datareporting.policy.dataSubmissionEnabled", false);\nuser_pref("browser.shell.checkDefaultBrowser", false);\nuser_pref("termsofuse.bypassNotification", true);\n')
    for round_ in range(ROUNDS):
        for name, path, options, profile in found:
            stop(path)
            arguments = [str(path), *options]
            if profile:
                arguments += [profile + str(profiles[name])] if profile.endswith("=") else [profile, str(profiles[name])]
            arguments.append(LONG.as_uri() if profile else str(LONG))
            since = time.perf_counter()
            subprocess.Popen(arguments)
            result = {"open": wait_for(FIRST, since)}
            time.sleep(4)
            maximize()
            time.sleep(2)
            picture().save(OUT / f"{name}-{round_}-open.png")
            click_middle()
            time.sleep(0.5)
            turns = [turn for turn in (turn_page() for _ in range(12)) if turn]
            result["turn"] = statistics.median(turns) if len(turns) > 6 else None
            since = time.perf_counter()
            press(END, control=True)
            result["end"] = wait_for(LAST, since, 40)
            picture().save(OUT / f"{name}-{round_}-end.png")
            press(HOME, control=True)
            back = wait_for(FIRST, time.perf_counter(), 40)
            press(ord("F"), control=True)
            time.sleep(1)
            for letter in "ZANZIBA":
                press(ord(letter))
                time.sleep(0.03)
            # Some look for it while it is typed. With the last letter it is the same for all.
            since = time.perf_counter()
            press(ord("R"))
            press(ENTER)
            result["find"] = wait_for(LAST, since, 60) if back else None
            if back and not result["find"]:  # SumatraPDF does not always take Enter right after a letter. Then it counts from the next one.
                since = time.perf_counter()
                press(ENTER)
                result["find"] = wait_for(LAST, since, 60)
            picture().save(OUT / f"{name}-{round_}-find.png")
            print(round_, name, {key: value and round(value) for key, value in result.items()}, flush=True)
            if round_:
                for key, value in result.items():
                    results[name][key].append(value)
            # Some open a file again where it was closed. They all have to show the first page.
            press(ESCAPE)
            click_middle()
            press(HOME, control=True)
            wait_for(FIRST, time.perf_counter(), 20)
            time.sleep(1)
            stop(path)
    return results


def without_windows():
    parts = sorted(map(str, FILES.glob("part-*.pdf")))
    to = OUT.parent / "merged.pdf"
    ways = {"OddPDFs": [str(COMMAND), "merge", *parts, "-o", str(to), "--yes"]}
    for name, tool, arguments in (("qpdf", "qpdf", ["--empty", "--pages", *parts, "--", str(to)]), ("MuPDF", "mutool", ["merge", "-o", str(to), *parts]), ("PDFtk", "pdftk", [*parts, "cat", "output", str(to)])):
        if shutil.which(tool):
            ways[name] = [shutil.which(tool), *arguments]
    results = {name: {"merge": [], "size": 0} for name in ways}
    for round_ in range(ROUNDS):
        for name, arguments in ways.items():
            to.unlink(missing_ok=True)
            since = time.perf_counter()
            run = subprocess.run(arguments, capture_output=True, text=True)
            took = (time.perf_counter() - since) * 1000
            if run.returncode or not to.exists():
                print(name, run.returncode, run.stderr[-500:])
                took = None
            else:
                results[name]["size"] = to.stat().st_size
            print(round_, name, took and round(took), flush=True)
            if round_:
                results[name]["merge"].append(took)
    return results


def middle(values):
    values = [value for value in values if value is not None]
    return round(statistics.median(values)) if len(values) >= 3 else None


commands, windows = without_windows(), watch_programs()
(OUT / "times.json").write_text(json.dumps({"windows": windows, "commands": commands}, indent=1))
print(f"\n{'':16}{'version':>18}{'open':>8}{'turn':>8}{'end':>8}{'find':>8}")
for name, one in windows.items():
    print(f"{name:16}{one['version']:>18}" + "".join(f"{str(middle(one[key])):>8}" for key in ("open", "turn", "end", "find")))
for name, one in commands.items():
    print(f"{name:16}merge {middle(one['merge'])} ms, {one['size'] / 1e6:.1f} MB")
