"""Writes the text of a release on GitHub. body.py <version> <repository>

The app shows what is under "What's new" after an update (ReleaseNotes in src/OddPdfs/Services/Updates.cs).
"""
import sys

version, repository = sys.argv[1:]
files = f"https://github.com/{repository}/releases/download/v{version}/App-OddPDFs-"
with open("docs/CHANGELOG.md", encoding="utf-8") as file:
    changes = file.read().strip()

print(f"""## What's new

{changes}

Found a bug? [Report it here](https://github.com/{repository}/issues/new/choose).

## Downloads

| Your computer | Download | |
| --- | --- | --- |
| Windows, most PCs (x64) | [Installer]({files}Setup-x64.exe) | [Portable]({files}Portable-x64.zip) |
| Windows on Arm | [Installer]({files}Setup-arm64.exe) | [Portable]({files}Portable-arm64.zip) |
| Mac with Apple silicon | [Disk image]({files}Mac-arm64.dmg) | |
| Mac with Intel | [Disk image]({files}Mac-x64.dmg) | |
| Linux, most computers (x64) | [AppImage]({files}Linux-x64.AppImage) | |
| Linux on Arm | [AppImage]({files}Linux-arm64.AppImage) | |

These files are not signed with a paid certificate, so Windows and macOS show a warning the first time. [How to open it anyway](https://jasperdevs.github.io/odd-pdfs/downloads/). `SHA256SUMS.txt` has the checksums. The other files are for automatic updates.""")
