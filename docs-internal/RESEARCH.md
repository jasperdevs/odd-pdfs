# Research

Three things were studied before any code: OddSnap itself, why it works, and the other PDF apps.
The competition, with a link for every claim, is in [COMPETITION.md](COMPETITION.md). This page is what follows from it.

## 1. OddSnap, as built

- One codebase. `src/OddSnap` is a WPF app. On Linux and macOS the same files compile against `OddSnap.Toolkit`
  (WPF's names, drawn with Skia, windows by Avalonia), and a generator does what WPF's XAML build step does.
- The look has one source: `Theme` (colors), `Look` (what differs per system), `Sizes` (every size), `Motion`,
  `WindowParts` (edges, headings, answer buttons) and `OddSnapWindowChrome`. Windows uses WPF-UI for Windows 11 controls,
  the Toolkit has `Looks/Linux.xaml` and `Looks/Mac.xaml`, and on a Mac the controls are Apple's own.
- Every text goes through `LocalizationService`, keyed by its English text, with one JSON file per language.
- Updates are Velopack from GitHub Releases, with a small "What's new" window that reads the release notes.
- Tests never touch the real desktop. Windows are drawn in memory (`OddSnap.Desktop.Tests`) in the Mac and GNOME looks.
- The site is React, Vite and Tailwind, built into `docs/` for GitHub Pages. Font: Onest.

## 2. Why OddSnap works

1. **One job, done at once.** You press a key and you have a screenshot. No project, no account, no start page.
2. **Nothing leaves the computer** unless you ask. That is a feature people can check, because the code is open.
3. **Small and instant.** 19 MB, 0.1 s. People notice speed before they notice features.
4. **It looks like the system.** No brand skin. It reads as a part of Windows, macOS or GNOME that was missing.
5. **Plain words.** "Recycle Bin", not "asset lifecycle". Short sentences. No exclamation marks, no hype.
6. **Sensible defaults, few questions.** Setup asks two or three things and is over.
7. **Free means free.** No tier, no watermark, no nag. Donations are a quiet link.
8. **Honest edges.** When something is not there, it says so.

For a PDF app that means: double-click a PDF and it is open before you can blink; every tool is one click from
there; the original file is never changed without asking; nothing is uploaded; nothing is locked.

## 3. The competition, in short

- **Fast apps only read.** SumatraPDF (10.6 MB, Windows only), Evince/Papers, Skim.
- **Complete apps are huge, paid or nagging.** Acrobat Reader is a 687 MB installer with ads and sign-in prompts;
  Pro is $19.99 a month. Foxit and PDF-XChange keep redaction, OCR or text editing for paying users, or watermark.
- **Free and complete is rare and closed.** PDFgear is free with no sign-up, but closed source, and not on Linux.
- **Open source is split.** One app to read (Okular), one to reorder (PDFsam, PDF Arranger), one to sign
  (Xournal++), one for OCR. Stirling-PDF does much, but it is a server in a wrapper with about 1 GB of memory.
- **Web tools want the file.** Contracts, IDs and medical forms are uploaded to someone else.
- **Fake redaction keeps happening.** Manafort's filing in 2019 and Justice Department files in December 2025 had
  black bars over text that could still be copied.
- **Things that do not survive another reader.** Skim notes, Okular form data and annotations, Preview and forms.

### Every good one must have
Instant open, smooth scrolling, tabs, search, thumbnails, outline, remembers the place. Forms that save so that
other readers show the values. Signing in two clicks. Standard annotations with their appearance, so they show
everywhere. Pages by dragging. Compress, password, print, pictures in and out. Never changes the original unasked.

### What they all get wrong
Limits that only show at the last step. Redaction that is paid or fake. Accounts, ads and assistants in a viewer.

### What would make someone switch
One small download that does all of it offline on all three systems, with real redaction that proves itself, and
a real signing tool on Linux.

## 4. What this decides for version 1

| From the first message | Decision |
|---|---|
| Reader: tabs, search, thumbnails, outline, links, dark pages, remembers place | In. This is the main job and comes first. |
| Pages: merge, split, reorder, rotate, delete, extract, insert PDFs and pictures | In. |
| Forms, signatures, highlight, draw, text, notes | In. All of them are standard annotations with their own appearance, so every reader shows them and they can still be moved. They can be made a part of the page. |
| Make smaller, with preview and size | In. |
| Password on and off | In (AES-256 when adding). |
| Real redaction | In, with tests that look for the removed text in the raw file. A page with a black-out always becomes a picture with the other words behind it, because that is the only way that leaves no trace. |
| Make scans searchable | In where the system reads text: Windows and macOS have it built in, Linux uses Tesseract if installed. |
| Pictures to PDF, PDF to pictures, print | In. |
| Editing existing text | **Out, and said plainly.** No free tool does it well; cover and retype instead. |
| Tray icon and global shortcuts, which OddSnap has | **Out.** A PDF app is a window with documents, not a helper that waits. |
| Certificates (digital signatures) | Out of version 1. A signed file is detected and the app warns before a change would break the signature. |
| Scripts in forms | Never run. The PDF engine is built without a script engine. |

## 5. The engine

- **PDFium** (BSD-3-Clause / Apache-2.0, prebuilt by bblanchon/pdfium-binaries without V8): reading, drawing,
  text, forms, annotations, page changes and saving. It is what Chrome uses, so broken files open.
- **Our own `Format` layer**: reads and writes the objects of a file, for every change, passwords (AES-256) and clean
  files after a black-out. PDFsharp was planned for this and dropped: it rewrites what it doesn't know, can't add to a
  signed file, and refuses many broken ones.
- **StbImageSharp / StbImageWriteSharp** (public domain / MIT): pictures in and out, in managed code. Windows and macOS add the kinds that they know, like HEIC.
- Reading text from scans: Windows.Media.Ocr, Apple Vision, Tesseract (as OddSnap does).

All allow GPL-3.0. MuPDF (AGPL), iText (AGPL) and Ghostscript (AGPL) were ruled out by their license.

## 6. The name

No app or product called OddPDFs, OddPDF or Odd PDFs was found (web, GitHub). Nearest: "OffPDF". Trademark
registers were not checked.
