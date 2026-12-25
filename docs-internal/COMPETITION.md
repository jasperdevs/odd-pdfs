# OddPDFs: the competition (researched 24 Dec 2026)

Every claim links to the page it came from. "Unverified" means I could not find or open a source. Reddit could not be read directly; community evidence comes from Hacker News, vendor forums, bug trackers and review sites.

## 1. Existing apps

| App | Price / licence | Platforms | What it does | Size |
|---|---|---|---|---|
| **Adobe Acrobat** (Reader free; Standard / Pro / Studio paid) | Standard $14.99, Pro $19.99, Studio $24.99 per month on an annual plan; Pro is $29.99 month-to-month; cancelling an annual plan after 14 days costs up to half the remainder ([adobe.com](https://www.adobe.com/acrobat/pricing.html)) | Win, Mac, mobile, web | The reference tool: edit, forms, sign, redact, OCR. Free Reader feature list unverified. | Reader 25.x Windows installer 687 MB; Acrobat on a Mac 2.18 GB, of which 435 MB is a bundled Chromium ([mjtsai.com](https://mjtsai.com/blog/2025/08/29/sizes-of-adobe-reader-installers-through-the-years/)) |
| **SumatraPDF** | Free, GPLv3 ([Wikipedia](https://www.wikipedia.org/wiki/SumatraPDF)) | Windows only | Very fast reader with tabs; highlight / underline / text annotations since 3.3 ([ghacks](https://www.ghacks.net/2021/07/07/pdf-reader-sumatrapdf-3-3-has-been-released/)). No page organising, forms, signing or OCR found. | 3.6.1 installer 10.56 MB, portable 9.57 MB ([sumatrapdfreader.org](https://www.sumatrapdfreader.org/download-free-pdf-viewer)) |
| **PDFgear** | Free, proprietary; "completely free", no sign-up ([pdfgear.com](https://www.pdfgear.com/), [Wikipedia](https://en.wikipedia.org/wiki/PDFgear)). How it earns money: not found. | Win, Mac, iOS, Android | Edit, annotate, convert, OCR (30+ languages), merge, split, sign, compress, ChatGPT-based "Copilot" | Unverified |
| **PDF-XChange Editor** | Free mode plus perpetual licence from $62 (Editor) / $79 (Plus), 1 year of updates ([pdf-xchange.com](https://www.pdf-xchange.com/product/pdf-xchange-editor)) | Windows 10+ | Very deep editor. Licensed features work in free mode but stamp a watermark on save ([vendor KB](https://www.pdf-xchange.com/knowledgebase/186-How-do-I-Remove-Demo-stamps-from-my-Document-and-why-are-they-there)) | Installer 383 MB (64-bit MSI); portable 155 MB ([same page](https://www.pdf-xchange.com/product/pdf-xchange-editor)) |
| **Foxit** (Reader free; Editor paid) | Editor about $129.99 a year, perpetual $209.99 (from [Capterra](https://www.capterra.com/p/249044/Foxit-PDF-Editor/pricing/), not Foxit's own page) | Win, Mac | Reader: read, comment, fill, sign. Editing text, OCR and permanent redaction need the paid Editor; AI needs an account ([foxit.com](https://www.foxit.com/pdf-reader/)) | Unverified |
| **Stirling-PDF** | Open core. Free for up to 5 users; Team $1 per user per month; manual tools "always free"; automation, AI and API use credits ([docs](https://docs.stirlingpdf.com/Plans-and-Pricing/)). Licence of some folders is not plain open source (unverified detail). | Desktop app, browser, self-hosted server | 50+ tools: merge, split, sign, redact, convert, OCR, compress; about 99.7k GitHub stars ([GitHub](https://github.com/Stirling-Tools/Stirling-PDF)) | Server JAR 123.8 MB for v2.0.0 ([SourceForge](https://sourceforge.net/projects/stirling-pdf/files/v2.0.0/)); desktop size unverified |
| **PDF24 Creator** | Free for private and commercial use, proprietary ([pdf24.org](https://tools.pdf24.org/en/creator)) | Windows 10/11 only | Offline toolbox: merge, split, compress, OCR, convert, virtual printer, reader | Unverified |
| **PDFsam Basic** | Free, AGPL-3.0; upsells paid Enhanced and Visual ([pdfsam.org](https://pdfsam.org/download-pdfsam-basic/)) | Win, Mac, Linux | Split, merge, rotate, mix, extract pages only | Needs 70 MB disk (same page) |
| **Okular** (KDE) | Free, GPLv2+ ([okular.kde.org](https://okular.kde.org/)) | "Multi-platform" | Reader with notes, highlight, verify and add digital signatures; many formats | Unverified |
| **Evince / Papers** (GNOME) | Free, GPL-2.0-or-later ([apps.gnome.org](https://apps.gnome.org/Papers/)) | Linux | Simple reader; highlight, ink, forms, digital signing listed. Papers is the newer fork ([It's FOSS](https://itsfoss.com/news/gnome-papers-hands-on/)) | Unverified |
| **Xournal++** | Free, GPL-2.0 ([GitHub](https://github.com/xournalpp/xournalpp)) | Linux, Mac, Win | Handwriting and drawing on top of PDFs; export to PDF. Not an editor. | Unverified |
| **macOS Preview** | Free with macOS | Mac | Fill and sign, annotate, combine, rotate, crop, password, reduce size ([Apple guide](https://support.apple.com/guide/preview/welcome/mac)). Redaction: unverified. | Built in |
| **PDF Expert** (Readdle) | $49.99 or $79.99 a year; $139.99 one-time, Mac only ([pdfexpert.com](https://pdfexpert.com/pricing)) | Mac, iPhone, iPad, web | Polished editor with AI "Copilot" question limits | Unverified |
| **Skim** | Free, open source (licence name not on its page) ([skim-app](https://skim-app.sourceforge.io/)) | Mac | Reader and note-taker for papers; LaTeX sync | Unverified |
| **Master PDF Editor** | Paid (price page not found). Free version is non-commercial and cannot edit text, optimise or sign ([code-industry.net](https://code-industry.net/free-pdf-editor/)) | Linux (others unverified) | Full editor when paid; unregistered output gets a watermark ([It's FOSS](https://itsfoss.com/pdf-editors-linux/)) | Unverified |
| **LibreOffice Draw** | Free, open source | Win, Mac, Linux | Opens a PDF as drawing objects and lets you change text ([It's FOSS](https://itsfoss.com/pdf-editors-linux/)) | Part of the office suite |
| **iLovePDF / Smallpdf** (web) | iLovePDF Premium $5 a month billed yearly; free tier has batch and file-size caps and no desktop app ([ilovepdf.com](https://www.ilovepdf.com/pricing)). Smallpdf limits free tasks per day; exact numbers unverified. | Browser, plus paid desktop | Single-purpose tools; files are uploaded to their servers | n/a |

## 2. What people praise and complain about

**Praise**
- Speed and small size: SumatraPDF is the usual free recommendation because Acrobat feels slow next to it ([AlternativeTo](https://alternativeto.net/software/adobe-reader/)).
- "Free and enough": PCWorld says PDFgear makes "a paid PDF editor unnecessary for many users", with accurate OCR ([PCWorld](https://www.pcworld.com/article/3302187/pdfgear-review.html)).
- Preview on Mac and Evince on Linux get loyal praise for staying out of the way ([Hacker News](https://news.ycombinator.com/item?id=45599545)).
- Pay once: PDF-XChange and PDF Expert both advertise perpetual licences as a selling point (links above).

**Complaints**
- **Bloat, ads, AI pushes (Acrobat).** A 687 MB reader installer; "sprinkled ads for Acrobat online services everywhere"; users opening it "to dismiss ads for A.I. features" ([mjtsai.com](https://mjtsai.com/blog/2025/08/29/sizes-of-adobe-reader-installers-through-the-years/)). A Hacker News story was titled "Acrobat is intrusive, slow and non-customizable" ([HN](https://news.ycombinator.com/item?id=45599545)).
- **Accounts and signing friction.** Adobe forum users report being "pestered to sign in" almost every launch before Fill & Sign works ([Adobe community](https://community.adobe.com/t5/acrobat-discussions/stop-sign-in-prompt-on-launch-of-acrobat-reader-on-macos/m-p/13914681)). PDFgear sends formal e-signing to a separate web service ([PCWorld](https://www.pcworld.com/article/3302187/pdfgear-review.html)).
- **Subscriptions and lock-in.** Adobe charges an early-cancel fee of up to half the remaining year ([adobe.com](https://www.adobe.com/acrobat/pricing.html)).
- **Upsells and watermarks.** PDF-XChange stamps output when you touch a licensed feature ([vendor KB](https://www.pdf-xchange.com/knowledgebase/186-How-do-I-Remove-Demo-stamps-from-my-Document-and-why-are-they-there)); Master PDF Editor watermarks unregistered output ([It's FOSS](https://itsfoss.com/pdf-editors-linux/)); Foxit Reader reviewers complain of in-app ads and update prompts ([Capterra](https://www.capterra.com/p/175376/Foxit-PDF-Reader/reviews/)).
- **Uploading private files.** Web tools need the file on their servers; iLovePDF is reported to delete after about 2 hours (third-party source, not confirmed on their own page: [SwifDoo](https://www.swifdoo.com/blog/is-ilovepdf-safe)). PDFsam and PDF24 both sell "files stay on your computer" as a feature (links above).
- **Fake redaction, two real incidents.** (a) January 2019: Paul Manafort's lawyers filed a PDF where "just by copying and pasting the redacted paragraph, it was possible to read the blacked-out parts" ([Vice](https://www.vice.com/en/article/paul-manafort-russia-case-redaction-fail)). (b) December 2025: some US Justice Department Epstein files had black bars over text that was still selectable and copyable ([Daring Fireball](https://daringfireball.net/linked/2025/12/23/trump-doj-pdf-redactions), [Washington Examiner](https://www.washingtonexaminer.com/?p=4357311)); how many pages were affected is disputed.
- **Annotations that do not show elsewhere.** Skim stores notes outside the PDF, so other viewers do not see them unless you export "with embedded notes", which then cannot be edited ([Skim manual](https://skim-app.sourceforge.io/manual/SkimHelp_41.html)). Okular bug: text annotations "are not displayed on most other pdf readers" ([KDE bug 415024](https://bugs.kde.org/show_bug.cgi?id=415024)); these reports are from 2015 to 2022 and may be fixed.
- **Forms that do not save.** "Form data saved by Okular isn't readable by Adobe Acrobat", still marked confirmed ([KDE bug 393206](https://bugs.kde.org/show_bug.cgi?id=393206)); "Evince won't save PDF form" ([Launchpad 1427972](https://bugs.launchpad.net/bugs/1427972)).
- **Preview bugs.** Howard Oakley: Preview has "more than its fair share of bugs" and mangled comments added by PDF Expert and Acrobat; a commenter says it gives a "false sense" of filling forms and can damage JavaScript forms ([mjtsai.com](https://mjtsai.com/blog/2025/08/21/inside-pdf-annotations/)). Radio buttons and checkboxes disappear after save ([Apple developer forum](https://developer.apple.com/forums/thread/847316)); annotations lost ([Apple discussions](https://discussions.apple.com/thread/255282944)).
- **Linux gaps.** Guides say Evince and Okular cannot place a signature picture, so people use Xournal++ or LibreOffice Draw as a workaround ([xmodulo](https://www.xmodulo.com/add-signature-pdf-document-linux.html), [Baeldung](https://www.baeldung.com/linux/fill-and-sign-pdfs)). No free Linux app found that does reading, organising, signing, redaction and OCR together.
- **Heavy runtime (Stirling).** Third-party guides report just under 1 GB RAM after start; the team says 2.6.0 cut memory and startup time by about 30% ([release notes](https://newreleases.io/project/github/Stirling-Tools/Stirling-PDF/release/v2.6.0), [FAQ](https://docs.stirlingpdf.com/FAQ/)).

## 3. The list

**Must have**
- Opens instantly, scrolls smoothly, tabs, search, thumbnails, outline, remembers position.
- Fill forms and save them so Acrobat, Preview and browsers show the same values.
- Sign with a saved drawn / typed / photo signature in two clicks, no account.
- Highlights and notes written as standard PDF annotations with appearance data, visible everywhere.
- Merge, split, reorder, rotate, delete, extract by dragging thumbnails.
- Compress, password on / off, print, images to and from PDF.
- Never changes the original file without asking.

**What they all get wrong**
- The fast ones only read (Evince, and SumatraPDF as it is released. Its test version of 3.7 adds forms, redaction, merging, and OCR, and runs on Mac and Linux too: checked December 24, 2026); the complete ones are huge, paid or nagging (Acrobat, Foxit, PDF-XChange).
- Free tiers hide limits until the last step: watermarks, daily caps, account walls.
- Redaction is either paid (Acrobat, Foxit Editor) or easy to fake with a black rectangle.
- Open source tools are split: one app to read, another to reorder, another to sign, another for OCR.
- Web tools make you upload documents such as contracts, IDs and medical forms.
- AI assistants and cloud services pushed into a document viewer.

**What would make someone switch**
- One small download that does all of the above offline, on all three systems, with no account, no ads, no watermark and no paid tier.
- Redaction that provably removes the text, with a built-in "try to select it" check.
- Compress with a before / after preview and size shown.
- Saved files that look the same in Acrobat, Preview, Chrome and Edge.
- A real signing and redaction tool on Linux.

## 4. Is the name taken?

- Web searches for "OddPDFs", "OddPDF" and "Odd PDFs" returned no app or product with that name.
- GitHub repository search for "oddpdf": 0 results ([GitHub search](https://github.com/search?q=oddpdf&type=repositories)).
- oddpdfs.com did not resolve (DNS lookup failed), so it looks unused; registration status was not checked with a registrar.
- Nearest similar name found: **OffPDF**, an open source desktop PDF app with an iPhone version ([listing](https://awesome.ecosyste.ms/projects/github.com%2FMcanKul%2Foffpdf)). Different word, but it sounds close.
- Not checked: trademark registers, app stores searched directly, oddpdf.com and other domain endings.

## 5. Editing existing text in free tools

It works badly, and leaving it out is honest.
- PDFgear, the best free one: a longer replacement word caused "awkward line breaks and overlapping text" that stayed after saving; it only worked cleanly on a simple PDF made from Word ([PCWorld](https://www.pcworld.com/article/3302187/pdfgear-review.html)).
- LibreOffice Draw imports each line as its own text box, swaps missing fonts and lets text run off the page; a bug asking for a proper fix was closed as won't-fix ([Ask LibreOffice](https://ask.libreoffice.org/t/pdf-text-editing-issue-all-sentences-imported-as-separate-text-boxes/129870), [bug 157292](https://www.libreoffice.org/bugzilla/show_bug.cgi?id=157292)).
- Okular, Xournal++ and PDF Arranger do not edit existing text at all ([It's FOSS](https://itsfoss.com/pdf-editors-linux/)).
- Foxit and Master PDF Editor keep text editing for the paid version ([foxit.com](https://www.foxit.com/pdf-reader/), [code-industry.net](https://code-industry.net/free-pdf-editor/)).
- Stirling-PDF's text editing quality: not checked.

Suggested wording for the app: "OddPDFs does not rewrite existing text. Add text on top, or cover and retype."
