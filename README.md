<p align="center">
  <img src="assets/readme/banner.webp" alt="OddPDFs, a free PDF app for Windows, Mac, and Linux" width="100%" />
</p>

<p align="center">
  Read, sign, change, rearrange, and black out PDFs on your own computer.
  <br />
  OddPDFs is fast, free, open source, and modern. No account, no ads, no uploads.
  <br />
  About 21 MB to download on Windows. It finds a word on the last of 3,000 pages in <a href="docs-internal/SPEED.md">4.0 seconds</a>.
</p>

<p align="center">
  <strong>Not out yet.</strong> The first version is being tested, and the downloads below work once it is released.
</p>

<p align="center">
  <a href="https://jasperdevs.github.io/odd-pdfs/downloads/"><img src="assets/readme/windows.svg" alt="Download for Windows" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-pdfs/downloads/"><img src="assets/readme/mac.svg" alt="Download for Mac" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-pdfs/downloads/"><img src="assets/readme/linux.svg" alt="Download for Linux" height="48" /></a>
  &nbsp;
  <a href="https://jasperdevs.github.io/odd-pdfs/"><img src="assets/readme/website.svg" alt="Website" height="48" /></a>
  &nbsp;
  <a href="https://discord.gg/SbqR2C2wBC"><img src="assets/readme/discord.svg" alt="Join the Discord" height="48" /></a>
</p>

<p align="center">
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest"><img src="assets/readme/version.svg" alt="Version 0.1.0" height="34" /></a>
  <a href="LICENSE"><img src="assets/readme/license.svg" alt="Open source under GPL-3.0" height="34" /></a>
</p>

<p align="center">
  <img src="assets/readme/tour.webp" alt="A tour of the features of OddPDFs" width="100%" />
</p>

<p align="center">
  From the maker of <a href="https://github.com/jasperdevs/odd-snap">OddSnap</a>, a free screenshot app.
</p>

## Install

<p align="center">
  <img src="assets/readme/all-three.webp" alt="OddPDFs on Windows, Mac, and Linux" width="100%" />
</p>

OddPDFs is not signed with a paid certificate, so Windows and macOS show a warning the first time. The steps are below. Only do this for a file from the website or from this page.

### Windows

<p>
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Setup-x64.exe"><img src="assets/readme/windows-x64.svg" alt="Windows: most PCs (x64)" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Setup-arm64.exe"><img src="assets/readme/windows-arm64.svg" alt="Windows: Arm64" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest"><img src="assets/readme/windows-portable.svg" alt="Windows: portable ZIP" height="48" /></a>
</p>

For Windows 11, and Windows 10 from version 2004. When Windows says that it protected your PC, press "More info", then "Run anyway".

The portable version needs no installation: [for most PCs](https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Portable-x64.zip), or [for Arm64](https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Portable-arm64.zip).

### Mac

<p>
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Mac-arm64.dmg"><img src="assets/readme/mac-arm64.svg" alt="Mac with Apple silicon" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Mac-x64.dmg"><img src="assets/readme/mac-x64.svg" alt="Mac with Intel" height="48" /></a>
</p>

For macOS 13 and newer. Open the file and drag OddPDFs into Applications. The first time you open it, macOS says that it can't check it:

1. Close the message.
2. Go to System Settings, Privacy & Security, and scroll down to Security.
3. Press "Open Anyway" and type your password. The button is there for about an hour.

### Linux

<p>
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Linux-x64.AppImage"><img src="assets/readme/linux-x64.svg" alt="Linux: most computers (x64)" height="48" /></a>
  &nbsp;
  <a href="https://github.com/jasperdevs/odd-pdfs/releases/latest/download/App-OddPDFs-Linux-arm64.AppImage"><img src="assets/readme/linux-arm64.svg" alt="Linux: Arm64" height="48" /></a>
</p>

For most distributions. Allow the file to run as a program, then open it:

```bash
chmod +x App-OddPDFs-Linux-x64.AppImage
./App-OddPDFs-Linux-x64.AppImage
```

Searching scanned pages needs Tesseract, which is in the software manager of your system as `tesseract-ocr` or `tesseract`.

## Everything it does

<details>
<summary><strong>Read</strong></summary>
<br />
<table>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/tabs.webp" alt="" width="100%" />
      <strong>Tabs</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/search.webp" alt="" width="100%" />
      <strong>Search</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/contents.webp" alt="" width="100%" />
      <strong>Contents and links</strong>
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/dark-pages.webp" alt="" width="100%" />
      <strong>Dark pages</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/two-pages.webp" alt="" width="100%" />
      <strong>Two pages at once</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/compare.webp" alt="" width="100%" />
      <strong>Compare two versions</strong>
    </td>
  </tr>
</table>

It also remembers where you were: close a long file, open it next week, and go on from the same page. F11 shows one page on the full screen, and a voice of your computer can read aloud.

</details>

<details>
<summary><strong>Pages</strong></summary>
<br />
<table>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/reorder.webp" alt="" width="100%" />
      <strong>Move pages</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/merge.webp" alt="" width="100%" />
      <strong>Merge files</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/turn.webp" alt="" width="100%" />
      <strong>Turn and delete</strong>
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/extract.webp" alt="" width="100%" />
      <strong>Take pages out</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/crop.webp" alt="" width="100%" />
      <strong>Crop</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/page-numbers.webp" alt="" width="100%" />
      <strong>Page numbers and watermarks</strong>
    </td>
  </tr>
</table>

You can also add pages from another PDF or a photo, and split a long file into several smaller ones. Headers and footers go on all pages at once, and several pages fit on one sheet, also as a booklet.

</details>

<details>
<summary><strong>Write</strong></summary>
<br />
<table>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/highlight.webp" alt="" width="100%" />
      <strong>Highlight and underline</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/draw.webp" alt="" width="100%" />
      <strong>Draw</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/text.webp" alt="" width="100%" />
      <strong>Write on a page</strong>
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/change-text.webp" alt="" width="100%" />
      <strong>Change the text</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/stamps.webp" alt="" width="100%" />
      <strong>Stamps</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/notes.webp" alt="" width="100%" />
      <strong>Notes</strong>
    </td>
  </tr>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/forms.webp" alt="" width="100%" />
      <strong>Fill in forms</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/sign.webp" alt="" width="100%" />
      <strong>Sign</strong>
    </td>
  </tr>
</table>

Click a line and type over it, or replace a word everywhere. Move and replace pictures, and add links, chapters, and form fields.

</details>

<details>
<summary><strong>Protect</strong></summary>
<br />
<table>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/black-out.webp" alt="" width="100%" />
      <strong>Black out for real</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/password.webp" alt="" width="100%" />
      <strong>Passwords</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/signed.webp" alt="" width="100%" />
      <strong>Careful with signed files</strong>
    </td>
  </tr>
</table>

Scripts never run. A PDF can have programs inside, and OddPDFs leaves them alone.

</details>

<details>
<summary><strong>Convert</strong></summary>
<br />
<table>
  <tr>
    <td width="33%" valign="top">
      <img src="assets/readme/features/smaller.webp" alt="" width="100%" />
      <strong>Make files smaller</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/scans.webp" alt="" width="100%" />
      <strong>Search scanned pages</strong>
    </td>
    <td width="33%" valign="top">
      <img src="assets/readme/features/to-word.webp" alt="" width="100%" />
      <strong>PDF to Word</strong>
    </td>
  </tr>
</table>

Photos become a PDF with a page for each, and any page can be saved as a picture. Text goes into a Word document, Markdown, or plain text, and tables go into a spreadsheet. Printing takes all pages or just some, with your highlights and notes in place.

</details>

What it does not do:

- **Rewrite whole pages.** You change one line at a time. A longer paragraph can go on below, but what comes after it does not move down. Some lines can't be changed, and OddPDFs says why.
- **Make a Word file that looks the same.** You get the text, headings, tables, and pictures, in one column and simpler than the page.
- **Sign with a certificate.** It puts your signature on the page. It does not make the kind that a computer can check.
- **Run scripts in forms.** Fields that fill in or add up by themselves stay as they are.
- **Talk to screen readers on Mac and Linux.** On Windows every button has a name that they can read. On the other two they find nothing yet.

## In the terminal too

Everything OddPDFs does, a script can do as well. The command `oddpdfs` comes with every download and works in any new terminal. It replaces no file without asking.

Make one file of several:

```bash
oddpdfs merge contract.pdf annex.pdf -o complete.pdf
```

Make every PDF in a folder smaller:

```bash
oddpdfs smaller *.pdf -o small/
```

Black out a name wherever it stands:

```bash
oddpdfs black-out letter.pdf --text "Jane Doe" -o public.pdf
```

Put a password on a file. It asks for one:

```bash
oddpdfs lock contract.pdf -o locked.pdf
```

Find a word in many files, with the results for a script:

```bash
oddpdfs find invoice *.pdf --json
```

[All commands](docs/COMMANDS.md)

A portable copy leaves your terminal alone until you switch on **Use in the terminal** in Settings.

## Languages

OddPDFs is only in English so far. The texts are in [`src/OddPdfs/Localization`](src/OddPdfs/Localization). If something sounds wrong, a correction is welcome.

## Build from source

You need the [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) or newer, and [Rust](https://rustup.rs) 1.95 or newer. OddPDFs uses code from OddSnap, which comes along as a submodule.

```bash
git clone --recurse-submodules --shallow-submodules https://github.com/jasperdevs/odd-pdfs.git
cd odd-pdfs
dotnet run --project src/OddPdfs                 # Windows
dotnet run --project src/OddPdfs.Desktop         # Linux and macOS
dotnet run --project src/OddPdfs.Cli -- --help   # the command line
```

All three come from the same code. [ARCHITECTURE.md](ARCHITECTURE.md) explains how that works.

## Contributing

Pull requests are welcome. For a larger change, open an issue first. For a question or an idea, [join the Discord](https://discord.gg/SbqR2C2wBC), one server for all Odd apps. Everybody can read issues, so don't attach files with private things in them. Donations help keep OddPDFs free.

<p>
  <a href="https://github.com/jasperdevs/odd-pdfs/issues/new/choose"><img src="assets/readme/report.svg" alt="Report a problem" height="48" /></a>
  &nbsp;
  <a href="https://ko-fi.com/T6T71X9ZAM"><img src="assets/readme/kofi.svg" alt="Donate on Ko-fi" height="48" /></a>
  &nbsp;
  <a href="https://www.paypal.com/paypalme/9KGFX"><img src="assets/readme/paypal.svg" alt="Donate with PayPal" height="48" /></a>
</p>
