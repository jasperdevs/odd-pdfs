# How OddPDFs is built

One app for three systems, on the look of [OddSnap](https://github.com/jasperdevs/odd-snap), with a PDF engine of its own.

```
src/OddPdfs.Engine          everything about PDFs, without a window
core                        the Rust engine: the heavy work with pictures
src/OddPdfs.Commands        everything the app does as commands, without a window
src/OddPdfs.Cli             the program for the terminal on Windows: one line that starts the commands
cli/Odd.Commands            how a command looks and behaves in all Odd apps, copied from odd-suite and not changed here
src/OddPdfs                 the app for Windows (WPF), and the source of the other two
src/OddPdfs.Desktop         the app for Linux and macOS: compiles src/OddPdfs again
src/OddPdfs.Toolkit         compiles OddSnap's Toolkit: WPF's names, drawn with Skia
src/OddPdfs.Generator       compiles OddSnap's generator, which does for XAML what WPF's build does
src/OddPdfs.Engine.Tests    the engine, with broken, locked, signed and large files
src/OddPdfs.Commands.Tests  every command, and that the pages about them are true
src/OddPdfs.Desktop.Tests   the Linux and macOS app in memory: used like a person would, with pictures of every window
src/OddPdfs.Tests           the windows of Windows, and what only Windows does
external/odd-snap           OddSnap's source, pinned to one commit and never changed here
site                        the website, built and published by GitHub
docs/CHANGELOG.md           what is new in the next release
docs/COMMANDS.md            all commands, written by a test: UPDATE_COMMANDS=1 dotnet test src/OddPdfs.Commands.Tests
docs/FEATURES.md            which command does what the window does
docs-internal               research, plan, what is shared with OddSnap
```

## The engine

Two halves that know the same file.

- **`Format`** reads and writes the file itself: `PdfFile` is a set of numbered objects that never changes. An edit makes the next one, which shares everything that stayed the same, so undo is only going back. Streams stay on the disk until somebody needs them. `Rescue` finds the objects of a file whose table is broken.
- **`Viewing`** is PDFium. It draws pages and finds letters, links, forms and the outline. It is built without a script engine, so scripts in a PDF can't run. After every edit `PdfDocument` gives it the new file from memory. PDFium may only be used by one thread at a time: `Pdfium.Gate`.
- **`Editing`** has the changes: pages, fields, notes, pictures, black-out, smaller. They only use `Format`.

`PdfDocument` puts them together and is what the app talks to.

### In Rust

`core/` does the work that took longest: opening, shrinking, and writing photos, and packing the pictures of blacked-out pages. `PictureWork` calls it. Everything around it is the family's shared start from [odd-suite](https://github.com/jasperdevs/odd-suite/tree/main/core): `border/` and `csharp/` are the same in every Odd app and not changed here, `engine/` is ours. `dotnet build` builds it too, so Rust has to be there. The numbers before and after are in [SPEED.md](docs-internal/SPEED.md), also for the parts that stay in C#.

- One call does all of a job, because every call copies the picture.
- A panic becomes an `EngineException`. A photo that Rust can't open goes to StbImageSharp, which also opens what is a little broken.
- `PictureWorkTests` compares it with the C# code that it took over from, kept there for that.

### Saving

- A file with a digital signature that only got notes or form entries: they are added at its end, so the signature still counts. Any other change breaks it, and the app asks first.
- Otherwise the file is written new, with only what is still used in it.
- Always into a new file next to the old one, which takes its place when it is complete (`SafeFile`). A full disk or a crash leaves the old one as it was. A file that another program changed meanwhile isn't replaced without asking.
- A locked file keeps its own lock: `Encryption` takes the key from the password that was typed and writes with the same
  one. So every password goes on working, also those that nobody typed here. New locks are AES-256.
- From the first change on the app works with a copy, because another program may write into the file meanwhile.

### Black-out

Drawing over something or taking letters out of a page leaves traces: other letters move, a font lists what is missing, a picture is only cut. So a page with a black-out is drawn as a picture of 300 dpi with the black in it, and only that goes into the file. Words that don't touch the black are written behind it, so they can still be searched. Notes, form entries, attachments of the page, metadata, thumbnails and older versions inside of the file go as well. The same happens everywhere else in the file: `Secrets` finds the text in bookmarks, form fields, and descriptions, also with other hyphens, spaces, or accents. `Unused` takes the pictures of that page out of lists that pages share. Then the pages, stamps, and fields that are left are read once more, and the app says where a part of the text still stands. Undo ends at saving. `EditingTests` and `ReviewTests` look for the words in every form in the raw bytes and unpacked streams of the result.

### Marks, sheets, and comparing

- **`PageMarks`** puts page numbers, headers, footers, and watermarks on pages. Each is a stream of its own in the page with `OddMark` in its dictionary. So exactly that can be replaced or taken away later. A program that writes all streams of a page into one takes the sign away.
- **`Sheets`** puts pages on other pages, as forms with their notes and fields in them. `Compare.Show` uses the same.
- **`Compare`** reads the text of both files as one long text without headers and footers (`ComparedText`), and finds what is the same (`WordDiff`). Which pages belong together follows from that. Then `ComparedLooks` draws the pages small, and looks for each part where the text around it went.

### Text

`TextRepair` puts right what PDFium gets wrong in files from browsers: letters drawn in several pieces, and words from right to left. The place of each letter matters for black-out, so a test does that with words of every alphabet.

### Changing the text that is there

`TextLines` finds the lines of a page in its commands, and writes only the letters again that are really different. Everything else on the page stays as it is, byte by byte. A letter that the font of the file doesn't have comes from one that looks like it. `TextCheck` then compares the new page with the old one, as somebody would who has both next to each other: outside of the line nothing may look different. If it does, or if a line can't be read, nothing is changed, and `TextProblem` says why. `PagePictures` moves, replaces, and removes pictures in the same way.

### Word, Markdown, text, and tables

`PageLayout` reads one page as a person does: columns, paragraphs, lists, tables with and without lines, and pictures. `DocumentLayout` puts the pages together, because only there it shows what is a heading and what is just repeated at the top of each page. `WordFile`, `MarkdownFile`, `TextFile`, and `TableFile` write that down. "Copy as a table" uses the same.

## The app

- **`App/`** starts it. A second start hands its files to the first (`OneInstance`).
- **`UI/MainWindow`** has the tabs and the toolbar, **`FileView`** is one open file, **`Reader`** its pages, **`PageGrid`** all pages at once, **`SidePanel`** thumbnails, outline, search and notes.
- **`OpenFile`** is the document behind them, and **`PageRenderer`** draws its pages in the background: the ones in the window first.
- **`*.Windows.cs`** is only for Windows. Its counterpart in `src/OddPdfs.Desktop` has the same class for the other two: printing, reading text in scans, letters as outlines, opening PDFs by a double-click.

A type or member that the Toolkit doesn't have is a compile error in `src/OddPdfs.Desktop`. Use something it has, because the Toolkit is OddSnap's. Anything that should react to the mouse has to be a `Panel` with a background there.

### In the terminal

`PdfCommands` in `src/OddPdfs.Commands` is the list of commands. The program for the terminal, the window ("Copy as command"), and the tests use it. `Host` is what is around it: the folder of the settings, the window, the path. Tests have one of their own, so none of them touches a printer or this computer.

- **Windows** takes `oddpdfs.exe` and `OddPDFs.exe` for the same name, so the command is in a folder of its own, `command\oddpdfs.exe`. It uses the PDFium of the app and does nearly everything itself, because a small program starts sooner than the app. Fonts, reading scans, printers, updates, and pictures that only Windows can read are in the app (`IAppParts`). For these it starts the app with `--terminal-file`, without a window and in the same terminal, and gives back its exit code.
- **Linux and macOS**: the app is the command. A link with the name `oddpdfs` starts it, and `CommandMode` sees that before anything with a window is made.
- **On the path**: setup and updates on Windows, and the first start of an AppImage. On a Mac somebody is asked first, because it changes `~/.zprofile`. Removing the app on Windows takes it off again. The switch in Settings is `InTerminal`.
- **Settings**: a window that is open gets a change through `RunningWindow`, or it would write its own over it.

`--terminal` in front makes the app a command everywhere, and `ODDPDFS_DATA` gives the command a folder of its own for settings. Then it can't change the path.

A new button, menu entry, or setting needs a line in `docs/FEATURES.md`. A test fails until it has one.

### The look

It is OddSnap's, from the same source files: `Theme`, `Look`, `Sizes`, `Motion`, `WindowParts`, `OddSnapWindowChrome`. Sizes come from `Sizes`, colors from `Theme` and the resources of the system's look. OddPDFs follows the system in dark and light and has no colors of its own outside of its logo, which is white on red, `#C2141B`. Each app of the Odd family has its own color there.

Every text goes through `Ui.T` with its English words as the key. A language is one more file in `src/OddPdfs/Localization`.

## Checks

Never test against your own files, and start nothing that opens a window over somebody's work. `--data <folder>` gives the app a folder of its own, `--check` makes it open the files it is given, write `logs/check.txt` and end.

- `.github/workflows/build.yml`: every push. All tests on Windows, Linux (x64 and Arm) and macOS (both kinds), qpdf, MuPDF and Poppler on files the engine wrote, the real app on a real screen, and pictures of every window as an artifact.
- `.github/workflows/real-files.yml`, by hand: files from LibreOffice, LaTeX, Chrome, Cairo, and others go through changing text and exporting, and Poppler and qpdf look at the results.
- `.github/workflows/use.yml`, by hand: a mouse and a keyboard use the real app on Windows, and every picture in which something changed is kept.
- `src/OddPdfs.Desktop.Tests/Playground.cs`: somebody who doesn't know the app can try it without a screen, with orders in a file.
- `.github/workflows/package.yml`: makes what people download, and on each system installs it, starts it, lets it update itself and removes it.
- `.github/workflows/release.yml`: a tag `v1.2.3` runs both and publishes the release.
- `.github/workflows/measure.yml`: start and memory next to OddSnap on the same machine.

## A release

1. The version is in `Directory.Build.props`, and only there.
2. Write what is new into `docs/CHANGELOG.md`, for people who use it.
3. Push a tag with a `v` in front of the version.

Certificates are secrets of the repository: `WINDOWS_SIGN_PFX_BASE64` and `WINDOWS_SIGN_PFX_PASSWORD`, `MAC_CERTIFICATE`, `MAC_CERTIFICATE_PASSWORD`, `MAC_NOTARY_APPLE_ID`, `MAC_NOTARY_TEAM_ID` and `MAC_NOTARY_PASSWORD`. Without them the packages are made all the same and are not signed.
