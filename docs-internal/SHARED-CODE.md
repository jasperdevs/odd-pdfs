# What OddPDFs shares with OddSnap

OddSnap's source is in `external/odd-snap`, a submodule pinned to a commit of its `main`. It is compiled from there and
never changed here. A newer OddSnap comes in by moving the submodule and running all tests.

## Compiled as it is

| What | For |
| --- | --- |
| `src/OddSnap.Toolkit`, `src/OddSnap.Generator` | Linux and macOS |
| `src/OddSnap/App.xaml`, `App/App.Look.Windows.cs` | styles, and Windows 11's controls in our colors |
| `src/OddSnap/Presentation/*` | theme, look, sizes, accent |
| `UI/Motion`, `WindowParts`, `OddSnapWindowChrome`, `WindowReveal`, `SnapLayouts`, `WindowPlacement`, `WheelScrolling`, `ThemedConfirmDialog`, `UiScale`, `PopupWindowHelper` | windows |
| `Native/Dwm`, `User32*`, `Shcore` | Windows |
| `Services/LocalizationService*`, `HttpContentReader`, `Helpers/HotkeyFormatter` | texts, release notes, names of keys |
| `src/OddSnap.Desktop`: `Presentation`, `Native`, `Platform` (without sound), window chrome, localization | Linux and macOS |

`Platform/Linux/LinuxDesktop`, `Portal` and `Platform/Systems` tell the system the name of the program. The build makes
copies with our name and compiles those (`NameFiles` in `OddPdfs.Desktop.csproj`). Nothing else in them is different.

## Our own version of a file

| Ours | OddSnap's | Why |
| --- | --- | --- |
| `Bridge/AppStoragePaths.cs` | `Services/AppStoragePaths.cs` | names our folders |
| `Bridge/AppDiagnostics.cs` | `Services/AppDiagnostics.cs` | a log without the parts for capturing |
| `Bridge/Shims.cs`, `OddPdfs.Desktop/App/Shims.cs` | several | the few members that shared files ask for, of classes we don't have |
| `App/App.cs` | `App/App.*.cs` | the class has OddSnap's name because `App.xaml` names it; what it does is ours |
| `UI/WhatsNewWindow.cs`, `Services/Updates.cs` | the same names | the same window and source of updates, for our repository |
| `scripts/desktop/pack.sh`, `scripts/desktop/Info.plist`, `scripts/windows/try.ps1` | the same names | our name, opening PDFs, and a test that updates and removes it |

## The commands

`core/border` and `core/csharp` are copies from [odd-suite](https://github.com/jasperdevs/odd-suite/tree/main/core), too. `core/engine` is ours.

`cli/Odd.Commands` is a copy from [odd-suite](https://github.com/jasperdevs/odd-suite), as its `cli/README.md` says. It is
never changed here. A newer one is copied over it. `site/src/components/Commands.tsx` comes from there too, with our texts.

## The design language

The look of the logo, the website and the words follows `design/` of [odd-suite](https://github.com/jasperdevs/odd-suite).
Colors and sizes are its tokens, in `site/src/tokens.css`. Its `design/logo/logo.py check` passes our
logo.

- Our own movement on the website is a page that turns over, with one corner folded. Titles are marked with a
  highlighter. OddSnap's frame with dots, its pointer and its flash are not used.
- The name is set in Oddface by the family's `font/wordmark.py`, which `scripts/make-logo.py` calls. `site/src/tokens.css` and
  `site/src/fonts` are copies from there, unchanged.

## Worth giving back

- `Look` and `WindowParts` could be a project of their own for the family. That is for OddSnap to decide.
- The Toolkit tells the system nothing about its controls: `AutomationProperties` are only stored. So screen readers work
  with OddPDFs on Windows, where every control has a name (`Everything_that_can_be_used_has_a_name`), and find an empty
  window on Mac and Linux. That needs peers for Avalonia's automation in the Toolkit, for every app of the family.
- `UiScale` makes windows larger, and not what opens over them. Menus and tips stay small, and so do dropdown lists on Mac and
  Linux. On Windows those lists grow twice, once by Windows and once by WPF-UI. Our `UI/MenuSizes.cs` does all of it right and
  could be in `UiScale` itself, for every app of the family.
- `Option` in `cli/Odd.Commands` keeps one `Match` for all threads and reads its groups when somebody asks for the name. The
  groups of a `Match` are filled in at the first question, so two command lines at the same time in one program can find an
  empty one (`NullReferenceException` in `Option.Name`). Reading name, short form, and value once in the constructor would
  end that. Our tests run several at once, so `Desk` asks every option for its name first.
- `WindowReveal.ShowWhenDrawn` shows the first window of a program after two frames. On a cold start that is too early by
  about 90 ms, and the welcome window is empty for that long. It could wait until the content was drawn once.
- Three things in the Toolkit that WPF does by itself, and every app of the family would like on Mac and Linux:
  a menu that is taller than the screen can't be scrolled, a tooltip stays over the menu that opens at the same place, and a
  scroll bar that has hidden itself does not come back when the mouse goes to the edge. We only work around the last two, in
  `TabStrip` and in `App.Hooks.cs`.
- When a dialog closes, `Owner.Activate()` gives the keys to the main window, also when another question is still open. So
  `Dialog` looks for that one first.
- On Windows a check box in our dialogs has no gap of its own to its text, on the others it has 8 (`Dialog.Check`).
- Whether the app is light or dark comes from `Theme`, which only asks the system, and what asks is private. A choice "Light, Dark,
  As the system" in every app would have to go there.
- On a Mac, Command+H hides the app, Command+Tab goes to another one, and F11 shows the desktop. We show Option+Command+F,
  Control+Tab, and Command+L there (`ShortcutsDialog`). A shared list of keys that a Mac takes away would help every app.
