# Plan

Kept current. Whoever continues should be able to start from this page.

How it is built is in [ARCHITECTURE.md](../ARCHITECTURE.md).

## Order
1. [x] Research (RESEARCH.md)
2. [x] Skeleton that builds: Windows app, Desktop app, Actions on three systems
3. [x] Engine: open, render, text, save, page operations, with tests and CLI
4. [x] Reader window: tabs, pages, zoom, search, thumbnails, outline, links, dark pages, remembers place
5. [x] Pages view: reorder, rotate, delete, extract, insert, merge, split
6. [x] Annotate, sign, forms
7. [x] Redaction with proofs
8. [x] Compress, password, OCR, pictures in/out, print
9. [x] Settings, first start, updates, What's new
10. [x] Logo, website, README with pictures
11. [x] Packaging, install, update and remove tested in Actions
12. [x] Fresh reviewer, twelve findings fixed, each with a test in `ReviewTests`
13. [x] The command `oddpdfs` for everything the window does, in every download
14. [x] The slowest parts of the engine in Rust, with the numbers from before and after in SPEED.md
15. [x] The same everywhere: glass on the Mac, Settings as in OddSnap, one font for headings, pictures of the app on a Mac
16. [x] Speed next to other programs: start "Speed" and "Measure", put the numbers into SPEED.md. The race on the website reads them from there
17. [x] Good to use, not only finished: every part tried, what felt glitchy fixed, and what people do weekly compared with the best apps (WEEKLY.md). New: changing text and pictures, replacing, crop, stamps, chapters, links, fields, page numbers, headers, watermarks, sheets, comparing, export to Word, Markdown, text and tables, full screen, reading aloud, more windows
18. [x] Eleven fresh testers tried the app, and what they found is fixed or written down in NEXT.md. `Playground.cs` shows the app to somebody without a screen: set ODDPDFS_PLAY to a folder
19. [ ] Final pictures from the "Pictures" run: download the `shots-*`, then `python scripts/make-pictures.py place`. Only a real Mac can make `scans`
20. [ ] The release, only when the owner says so: a tag `v0.1.0`, then `site/src/data/release.json` to true, the README with its download part again (commit 7303d77 has it, with badge, buttons, and install steps), `home.compareSoon` out of the website, and "not out yet" out of four blog posts

What is known and left for the next version is in [NEXT.md](NEXT.md).

## Later, not in version 1
- Other languages, once the texts have settled. Every text already goes through `Ui.T`.
- Signing with a certificate. What else is left out, and why, is at the end of WEEKLY.md.
- Packages for winget, Homebrew and Flathub: the owner decides.

## Notes
- Making a file smaller works on pictures and on what is there twice. Fonts stay as they are.
- HEIC and WebP open where the system can read them.
