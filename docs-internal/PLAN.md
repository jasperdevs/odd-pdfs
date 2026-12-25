# Plan

Kept current. Whoever continues should be able to start from this page.

## Layout
```
src/OddPdfs.Engine         PDF work, no windows (PDFium shows, own code changes)
src/OddPdfs.Cli            `oddpdfs` command line over the engine
src/OddPdfs.Engine.Tests   tests of the engine, including redaction proofs
src/OddPdfs                the Windows app (WPF), and the source of the others
src/OddPdfs.Toolkit        compiles external/odd-snap's Toolkit sources
src/OddPdfs.Generator      compiles external/odd-snap's XAML generator
src/OddPdfs.Desktop        Linux and macOS: compiles src/OddPdfs again
src/OddPdfs.Desktop.Tests  windows in memory, with pictures
site/ -> docs/             website (GitHub Pages)
```

## Order
1. [x] Research (RESEARCH.md)
2. [x] Skeleton that builds: Windows app, Desktop app, Actions on three systems
3. [x] Engine: open, render, text, save, page operations, with tests and CLI
4. [ ] Reader window: tabs, pages, zoom, search, thumbnails, outline, links, dark pages, remembers place
5. [ ] Pages view: reorder, rotate, delete, extract, insert, merge, split
6. [ ] Annotate, sign, forms
7. [ ] Redaction with proofs
8. [ ] Compress, password, OCR, pictures in/out, print
9. [ ] Settings, first start, updates, What's new
10. [ ] Logo, website, README
11. [ ] Packaging, release workflow, install test in Actions
12. [ ] Fresh reviewer, fixes, release, report

## State
See the checkboxes. Notes on what is half done go below.
