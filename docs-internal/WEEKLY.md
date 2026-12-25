# What people do with PDFs every week

Checked on 25 December 2026. Compared: Adobe Acrobat, PDF Expert, PDFgear and Stirling PDF.

How to read this:
- "How often" is my judgment. I found no independent survey. Smallpdf says that making files smaller (34%), signing (19%) and PDF to Word (16%) are its most used tools ([Smallpdf](https://smallpdf.com/pdf-statistics), seen only as a search excerpt).
- Clicks are counted from the steps in the help pages, after the file is open. Nobody timed them in the apps.
- **(A)** means an Adobe page that blocked direct reading. I read search excerpts of it, not the whole page.
- "OddPDFs now" comes from the code and docs in this project. I did not run the app for it.

| What people do | How often | Best app and how it does it | OddPDFs now |
|---|---|---|---|
| Read a file and go on at the same page | weekly | Best app not checked. In Stirling it is still an [open request with 17 votes](https://github.com/Stirling-Tools/Stirling-PDF/issues/5520). | Yes. It works by itself. |
| Open a recent file | weekly | PDF Expert shows recent files in every new tab and in [File, Open Recent](https://support.readdle.com/pdfexpert/en_US/managing-files-and-folders/recents-and-favorites). 1 to 2 clicks. | Partly. 12 files on the start page. The start page is hidden while a file is open. No pinned files. |
| Search in the file | weekly | PDF Expert has match case, whole words, and [search in all tabs](https://support.readdle.com/pdfexpert/en_US/reading-pdfs/use-smart-search). | Yes. A list of results, match case and whole words. This file only. |
| Copy text | weekly | All four. Select and Ctrl+C. | Yes. |
| Zoom and move around the page | weekly | Acrobat has a [Hand tool on H, and Space for a moment (A)](https://helpx.adobe.com/acrobat/using/keyboard-shortcuts.html). | Awkward. Space and drag, or the middle button, both work. No button and no hint shows it. |
| Print | weekly | Acrobat puts [many pages on a sheet, booklets (A)](https://helpx.adobe.com/acrobat/desktop/print-documents/booklets-posters-banners/print-booklets.html) and posters in its print window. | Partly. Pages, copies and both sides. No booklet, no pages per sheet, no choice of size. |
| Fill in a form | weekly | Acrobat and PDF Expert. [Click a field and type](https://support.readdle.com/pdfexpert/en_US/fill-and-sign-pdfs/fill-out-pdf-forms) (this page was not checked). | Yes. |
| Sign with a saved signature | weekly | PDF Expert. [Fill & Sign](https://support.readdle.com/pdfexpert/en_US/fill-and-sign-pdfs/sign-pdf-documents) (this page was not checked). | Yes. Sign, choose, click on the page. 3 clicks. |
| Highlight and add notes | weekly | All four. | Yes. 1 click and a drag. |
| Merge files | weekly | Stirling has [Merge in quick access](https://docs.stirlingpdf.com/Tools/). | Yes. From the More menu. Chapters come along. |
| Make a file smaller | weekly | Stirling has [Compress in quick access](https://docs.stirlingpdf.com/Tools/). | Yes. With a preview. It has no "below 500 KB" goal, which PDFgear writes [a guide](https://www.pdfgear.com/how-to/reduce-pdf-file-size-below-500-kb.htm) about. |
| Change text that is in the file | weekly | PDF Expert. [Edit, click a paragraph, type, click outside](https://support.readdle.com/pdfexpert/en_US/edit-pdfs/edit-text-in-pdf-files). 3 clicks. PDFgear is free: [Edit, Edit Text, click, type](https://www.pdfgear.com/pdf-editor-reader/how-to-edit-pdf-on-windows.htm). Long words can still [break the lines](https://www.pcworld.com/article/3302187/pdfgear-review.html). | No. People must black out or cover, then write on top. "Change text" in the menu only changes text that was added as a note. |
| PDF to Word | weekly | PDF Expert. [Export, Word, name, Save](https://support.readdle.com/pdfexpert/en_US/file-conversion/export-to-other-formats). 3 clicks. Acrobat needs a [paid plan (A)](https://helpx.adobe.com/reader/desktop/export-pdf.html). | No. |
| Turn, delete and reorder pages | weekly | All four use page pictures that you drag. | Yes. |
| Turn only the view, not the file | weekly | Acrobat. [View, Rotate view (A)](https://helpx.adobe.com/acrobat/desktop/edit-documents/organize-pages/rotate-pages.html). Edge uses [Ctrl+]](https://support.microsoft.com/en-us/microsoft-edge/keyboard-shortcuts-in-microsoft-edge-50d3edab-30d9-c7e4-21ce-37fe2713cfad). The file stays as it was. | Awkward. Ctrl+R turns the page in the file. The app asks to save it when you close. |
| Full screen, or show slides | weekly | Acrobat. [Ctrl+L, arrows for the pages, Esc (A)](https://helpx.adobe.com/acrobat/using/viewing-pdfs-viewing-preferences.html). 1 key. PDF Expert on a Mac needs [three settings first](https://support.readdle.com/pdfexpert/en_US/tips-and-tricks/presentation-mode). | No. No menu entry and no key. |
| Split a file or take pages out | weekly | Stirling and PDF Expert. Choose pages, then extract. | Yes. |
| Pictures to PDF, and PDF to pictures | weekly | Stirling. [Convert, choose the kind, Convert Files](https://docs.stirlingpdf.com/Tools/Guides/Convert/). | Yes. |
| Copy a table into a spreadsheet | weekly | Acrobat. [Select, right-click, Export Selection As, CSV or Excel (A)](https://helpx.adobe.com/acrobat/using/exporting-pdfs-file-formats.html). Stirling [finds tables](https://docs.stirlingpdf.com/Tools/Guides/Convert/) and writes CSV or Excel. | Awkward. The selection is copied as plain text. Nothing knows rows and columns. |
| PDF to text or Markdown | monthly | Stirling. [Convert to TXT or Markdown](https://docs.stirlingpdf.com/Tools/Guides/Convert/). About 4 clicks. | Awkward. Select all and copy, or `oddpdfs text` in the terminal. No Markdown. |
| Add page numbers | monthly | PDFgear. [Edit, Page Number, Add, choose place, OK](https://www.pdfgear.com/pdf-editor-reader/how-to-add-page-numbers-to-a-pdf.htm). About 5 clicks. The cover can stay without a number. | No. |
| Crop pages | monthly | Stirling. [Drag the area, or Auto-crop whitespace, then Apply](https://docs.stirlingpdf.com/Tools/Guides/Page-Operations/). PDF Expert crops [this page or all pages](https://support.readdle.com/pdfexpert/en_US/annotate-pdfs/content-selection-tool). PDFgear only does [one page at a time](https://www.pdfgear.com/windows-user-guide/crop-pages.htm). | No. |
| Add a stamp such as Approved or Paid | monthly | PDF Expert. [Fill & Sign, Stamp, choose, click](https://support.readdle.com/pdfexpert/en_US/annotate-pdfs/insert-stamps-to-pdfs). 4 clicks. Own stamps can show today's date. | Awkward. Only an own picture, or a typed text. No ready stamps, no date. |
| Add a watermark | monthly | PDFgear. [Edit, Watermark, Create, type, OK](https://www.pdfgear.com/windows-user-guide/watermarked-pdf.htm). About 4 clicks for all pages. | No. Written text goes on one page only. |
| Add a header or footer | monthly | PDF Expert. [Edit PDF, Header and Footer, Add Text](https://support.readdle.com/pdfexpert/en_US/reading-pdfs/add-page-numbers-bates-numbers-and-text). | No. |
| Compare two versions | monthly | Stirling is free. [Choose both files, Compare](https://docs.stirlingpdf.com/Tools/Guides/Compare/). Red is gone, green is new. It works on your own device. Acrobat has [Compare files (A)](https://helpx.adobe.com/acrobat/using/compare-documents.html). | No. |
| See two files side by side | monthly | Acrobat. [Window, Tile, Vertically (A)](https://helpx.adobe.com/acrobat/using/adjusting-pdf-views.html). Stirling users [ask for it](https://github.com/Stirling-Tools/Stirling-PDF/issues/6140). | No. Files are tabs in the window. A tab can't be pulled out. |
| Make a scan searchable | monthly | Stirling has [OCR in quick access](https://docs.stirlingpdf.com/Tools/). | Yes. |
| Set a password, or take it off | monthly | All four. | Yes. |
| Black out for good | monthly | Stirling has [Redact](https://docs.stirlingpdf.com/Tools/). | Yes. |
| Replace, move or take out a picture | monthly | Acrobat. [Edit, click the picture, Replace image (A)](https://helpx.adobe.com/acrobat/desktop/edit-documents/edit-images-or-objects/modify-image.html). PDF Expert [does it too](https://support.readdle.com/pdfexpert/en_US/edit-pdfs/edit-images-in-pdfs). About 3 clicks. | No. Only pictures that were added as a note can be moved. |
| Mark a page to find it again | monthly | PDF Expert. [One click in the top right corner of the page](https://support.readdle.com/pdfexpert/en_US/reading-pdfs/bookmark-pages). | No. |
| Read one page at a time | monthly | SumatraPDF has [C for continuous or not](https://www.sumatrapdfreader.org/docs/Keyboard-shortcuts). Acrobat has [four page displays (A)](https://helpx.adobe.com/archive/acrobat/X/standard/acrobat_X_standard_help.pdf), from an old manual. | Partly. One long column, or two pages side by side. No page by page. No cover on its own. |
| Read aloud | monthly | Edge. [Ctrl+Shift+U](https://support.microsoft.com/en-us/microsoft-edge/keyboard-shortcuts-in-microsoft-edge-50d3edab-30d9-c7e4-21ce-37fe2713cfad). 1 key. PDFgear: [Tools, Reader](https://www.pdfgear.com/pdf-editor-reader/read-pdf-out-loud.htm). | No. |
| Copy a part of a page as a picture | monthly | Acrobat has a Snapshot tool (not checked). SumatraPDF uses [Ctrl and drag](https://www.sumatrapdfreader.org/docs/Keyboard-shortcuts) to select an area. | Partly. Only the whole page as a picture. |
| Make the form and notes fixed (flatten) | monthly | PDF Expert. [File, Save as Flatten, Save](https://support.readdle.com/pdfexpert/en_US/managing-files-and-folders/save-the-file-as-flatten). 3 clicks. | Yes. 3 clicks. It is called "Make notes and forms fixed". The word "flatten" is only in the terminal. |
| Add and edit chapters | monthly | PDF Expert. [Outline tab, plus, right-click to rename](https://support.readdle.com/pdfexpert/en_US/reading-pdfs/create-a-table-of-contents-in-a-pdf-file). Stirling can [nest and reorder](https://docs.stirlingpdf.com/Tools/Guides/Content-Editing/). | No. Reading only. Merging and deleting pages keeps them right. |
| Search all files in a folder | monthly | Acrobat. [Ctrl+Shift+F, choose a folder (A)](https://helpx.adobe.com/acrobat/using/searching-pdfs.html). | Awkward. Only `oddpdfs find` with many files. |
| Change title and author | rarely | Stirling. [Change Metadata, with "Delete all metadata"](https://docs.stirlingpdf.com/Tools/Guides/Content-Editing/). PDFgear has it [since 2024](https://www.pdfgear.com/whats-new). | No. "About this file" only shows it. |
| Add or change a link | rarely | PDF Expert. [Edit, Link, drag, type the address](https://support.readdle.com/pdfexpert/en_US/edit-pdfs/work-with-to-page-and-to-web-links). | No. Links can be followed. |
| Make a form with fields | rarely | Acrobat. [Prepare a form finds the fields by itself (A)](https://helpx.adobe.com/acrobat/desktop/work-with-pdf-forms/create-forms/convert-to-forms.html). Stirling has [the same idea](https://docs.stirlingpdf.com/Tools/). This is the most wanted request there, with [57 votes](https://github.com/Stirling-Tools/Stirling-PDF/issues/320). | No. |
| Make all pages A4 or Letter | rarely | PDF Expert. [Right-click a page, Page Resize, choose size and pages](https://support.readdle.com/pdfexpert/en_US/managing-files-and-folders/page-resize). | No. |
| Sign with a certificate | rarely | Stirling. [Sign with Certificate](https://docs.stirlingpdf.com/Tools/), and it checks signatures too. | No. The app says that a signature is there. It can't check who it is from. |
| Measure on a plan | rarely | PDF Expert. [Measure, Calibrate, then Distance or Area](https://support.readdle.com/pdfexpert/en_US/construction-tools/scale-and-measure-drawings). Paid. | No. |

## Keyboard shortcuts people expect

Sources: [Adobe (A)](https://helpx.adobe.com/acrobat/using/keyboard-shortcuts.html), a [list of Acrobat keys](https://ipac-docs.jacow.org/PaperEditing/Editing/shortcuts/) from a conference office, [SumatraPDF](https://www.sumatrapdfreader.org/docs/Keyboard-shortcuts), [Firefox](https://github.com/mozilla/pdf.js/wiki/Frequently-Asked-Questions), [Edge](https://support.microsoft.com/en-us/microsoft-edge/keyboard-shortcuts-in-microsoft-edge-50d3edab-30d9-c7e4-21ce-37fe2713cfad).

Missing, or different, in OddPDFs:

| Key | What people expect | OddPDFs now |
|---|---|---|
| Ctrl+0 | Whole page in Acrobat (old Adobe manual, A) and SumatraPDF | Fit width. The other way round. |
| Ctrl+2 | Fit width in Acrobat and SumatraPDF | Whole page. The other way round. |
| Ctrl+L | Full screen in Acrobat (A), slides in SumatraPDF | Nothing |
| F11 | Full screen in Edge and SumatraPDF | Nothing |
| F5 | Slides in SumatraPDF | Nothing |
| Ctrl+H | Read mode without toolbars in Acrobat (list) | Nothing |
| H and V | Hand and Select in Acrobat (A, must be switched on). H is Hand in Firefox too | Nothing |
| Ctrl+Shift++ and Ctrl+Shift+- | Turn the view in SumatraPDF. R does it in Firefox | Zooms |
| Ctrl+[ and Ctrl+] | Turn the view in Edge | Go back and forward |
| Ctrl+G | Next result in Acrobat (list), Edge and Firefox | Go to page, as in SumatraPDF |
| Ctrl+Shift+N | Go to page in Acrobat (A) | Nothing |
| Ctrl+Shift+F | Search in many files in Acrobat (A) | Nothing |
| Ctrl+B | Add a bookmark in Acrobat (list). A favorite in SumatraPDF | Nothing |
| Ctrl+Shift+D, Ctrl+Shift+I | Delete pages, insert files in Acrobat (A) | Nothing |
| Ctrl+Shift+T | Open the closed tab again in Edge | Nothing |
| Ctrl+Shift+Y (Acrobat, A) or Ctrl+Shift+U (Edge) | Read aloud | Nothing |

Already right: Ctrl+O, S, Shift+S, P, W, F, D, Z, Y, A, C, 1, plus, minus, Ctrl+Tab, F3, Shift+F3, F4, Alt+Left, Alt+Right, Home, End, Page Up, Page Down, Space, Space and drag.

## What users complain is missing in free PDF apps

- **Making form fields.** The most voted request in Stirling, 57 votes. Now done there ([issue 320](https://github.com/Stirling-Tools/Stirling-PDF/issues/320)). A PDFgear review also found [no tool for it](https://www.pcworld.com/article/3302187/pdfgear-review.html). PDFgear now says [it has one](https://www.pdfgear.com/pdf-form/).
- **Changing text in the file.** Second in Stirling, 46 votes. Now done there ([issue 1141](https://github.com/Stirling-Tools/Stirling-PDF/issues/1141)).
- **Find and replace.** PDFgear can find, but not replace ([Product Hunt](https://www.producthunt.com/products/pdfgear/reviews)).
- **More windows, and tabs that can be pulled out.** The top request in SumatraPDF, 81 votes, closed since ([issue 18](https://github.com/sumatrapdfreader/sumatrapdf/issues/18)).
- **A better crop.** Only some pages ([6216](https://github.com/Stirling-Tools/Stirling-PDF/issues/6216)), and really removing what is outside ([2652](https://github.com/Stirling-Tools/Stirling-PDF/issues/2652)).
- **Real chapters in the file.** Okular keeps its bookmarks outside the PDF, and they break when the file moves ([KDE 414914](https://bugs.kde.org/show_bug.cgi?id=414914)). The maintainer does not want to add editing.
- **Printing like Acrobat.** Fit, many pages on a sheet, booklet, turn by itself ([KDE 382246](https://bugs.kde.org/show_bug.cgi?id=382246)). PDFgear users want the original paper size ([Product Hunt](https://www.producthunt.com/products/pdfgear/reviews)).
- **Tables that paste well.** A SumatraPDF user compared it with Foxit, and the pasted data was not usable ([issue 2158](https://github.com/sumatrapdfreader/sumatrapdf/issues/2158)).
- **A visible hand tool.** Acrobat users were upset when the new design hid it ([Adobe community](https://community.adobe.com/questions-9/i-m-shocked-that-the-hand-tool-is-no-longer-available-1299701)).
- **No nagging.** 32 votes to hide "Upgrade to Pro" in Stirling ([issue 2974](https://github.com/Stirling-Tools/Stirling-PDF/issues/2974)).

Not checked: Reddit, G2 and Mozilla Connect. They blocked reading or showed no posts.
