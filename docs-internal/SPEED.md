# Speed

What was measured, on what, and how to measure it again. Nothing about speed is said on the website or in the README that does not stand here.

## Next to other apps

<!-- speed -->
| Finding a word on the last of 3,000 pages | Time |
|---|---|
| OddPDFs 0.1.0 | 4.0 s |
| Firefox 162.0 | 7.4 s |
| SumatraPDF 3.6.1 | 9.5 s |
| Microsoft Edge 159.0 | 36.3 s |

The middle of 5 runs with the same file on one of GitHub's Windows computers, on December 25, 2026. SumatraPDF opens files faster than OddPDFs.
<!-- /speed -->

The other times, from the same runs:

| | OddPDFs 0.1.0 | SumatraPDF 3.6.1 | Microsoft Edge 159.0 | Firefox 162.0 |
|---|---|---|---|---|
| Opening the 3,000 pages, until the first is on the screen | 1.21 s | **0.41 s** | 1.25 s | 1.92 s |
| One page further | 47 ms | **31 ms** | 32 ms | 32 ms |
| From the first page to the last | 63 ms | **32 ms** | 81 ms | 65 ms |

| Merging 20 files with 2,000 pages, without a window | Time | The new file |
|---|---|---|
| OddPDFs 0.1.0 | 339 ms | 58.5 MB |
| qpdf | 347 ms | 58.8 MB |
| MuPDF | 442 ms | 58.8 MB |

- What the browsers and SumatraPDF find is the same. Edge counts all places before it goes to the first one. OddPDFs lists them beside the page.
- The computer refreshes its screen about every 16 ms, so differences of that size say little.
- qpdf and MuPDF are the versions that Chocolatey had that day.
- qpdf and OddPDFs are so close that another computer may turn them round.
- Adobe Acrobat and Foxit are not here, because they ask to agree to terms first, and nobody did that for a test.

## Goals

Measured with `scripts/windows/measure.ps1` on GitHub's Windows machine on December 24, 2026, one start right after the setup, then five more, of which the middle one counts. OddSnap 0.11.0 ran on the same machine right after.

| | Goal | OddPDFs 0.1.0 | OddSnap 0.11.0 | |
|---|---|---|---|---|
| Start, when it ran before | 0.5 s | 562 ms, and 491 ms with a file | 767 ms | Quicker than OddSnap, and missed by a little without a file |
| Very first start | 1.5 s | 2.4 s | 1.4 s | Missed. OddPDFs was the first to start on that machine, so it probably also waited for .NET to come from the disk. Not measured the other way around |
| Memory | not more than OddSnap | 53 MB, and 98 MB with a file | 82 MB | Met without a file |
| Download | small | 20.9 MB | 18.0 MB | Unpacked, PDFium is 7.9 MB and the Rust engine 1 MB |
| Doing nothing | 0 % | 16 ms of processor time in 25 s, with 3,000 pages open, on a desktop PC | | Met |
| Turning a page | 100 ms | 47 ms | | Met |

Why the start is not quicker: on a desktop PC the window shows after about 775 ms. About 105 go by before the first line of ours runs, 180 while WPF starts, 80 for settings and styles, 210 to build the window, and 200 to show it. More than 100 of the 210 are the first time that WPF puts one part into another, whatever the part is. PDFium is loaded meanwhile on another thread, which saves about 30 ms, and the start page is only made when no file is opened. SumatraPDF is written in C++ without such a base and is quicker to open.

## What moved to Rust, and what did not

Release build on a desktop PC with Windows 11, December 24, 2026. The middle of 5 runs, the first one not counted. The files are from `scripts/speed/files.py`: 3,000 pages with 150 photos (`long.pdf`), and 100 pages with 5 photos (`part-01.pdf`).

| | C# | Rust | |
|---|---|---|---|
| Making 3,000 pages with photos smaller | 3.9 s | 2.0 s | Rust |
| Making 100 pages with photos smaller | 293 ms | 100 ms | Rust |
| Blacking out 20 pages | 4.8 s | 2.0 s | Rust |
| A page as PNG | 433 to 1,035 ms | 41 to 89 ms | Rust, same pixels, smaller files |
| One photo, opened, shrunk, and written | 36 ms | 17 to 20 ms | Rust, 7 % smaller |
| A blacked-out page with a photo | 380 to 481 ms | 156 ms | Rust |
| Shrinking pixels alone | 7.5 ms on 4 cores | 10 ms on one | Rust, as a part of the photo above |

These stay in C#, because they are not slow or because the time goes elsewhere:

| | Time | Why |
|---|---|---|
| Opening 3,000 pages | 2 ms | Only what is needed is read |
| The first page of it | 46 ms | PDFium draws it, in C++ |
| Finding a word in text that was read before | 70 ms | |
| Reading the text of 3,000 pages | 2.6 s | All of it is PDFium. It was 4.0 s until we stopped asking for what we don't need |
| Turning a page and saving 3,000 pages | 310 ms | Most of it is the disk |
| Merging 20 files with 2,000 pages | 267 ms | |

PDFium itself stays. It is the drawing engine of Chrome, fast, and tested by billions.

## Again

- **Next to others:** start "Speed" on GitHub Actions. It makes the files, installs the newest version of each program, and puts the times and pictures of every round into the download `speed`. `scripts/speed/race.py` says at its top what each number means. It presses keys, so it only runs there.
- **Size, start, and memory:** start "Measure" on GitHub Actions.
- **Never slower without anybody knowing:** `SpeedTests` in `src/OddPdfs.Engine.Tests` run with every change.
