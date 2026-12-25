"""Gives the files of a release names that people understand. labels.py <tag> <repository>

GitHub shows these instead of the file names, which stay the same because installed copies download files by name.
"""
import json
import subprocess
import sys

tag, repository = sys.argv[1:]
SYSTEMS = {"win-x64": "most PCs (x64)", "win-arm64": "Windows on Arm", "osx-arm64": "Macs with Apple silicon", "osx-x64": "Macs with Intel",
           "linux-x64": "Linux (x64)", "linux-arm64": "Linux on Arm"}


def label(name):
    if name == "SHA256SUMS.txt":
        return "Checksums"
    plain = name.replace("-Mac-", "-osx-").replace("-Linux-", "-linux-").replace("-Setup-", "-Setup-win-").replace("-Portable-", "-Portable-win-")
    system = next((text for key, text in SYSTEMS.items() if key in plain), None)
    if system is None:
        return None
    if name.endswith((".AppImage", ".dmg")):
        return f"OddPDFs for {system}"
    if "-Setup-" in name:
        return f"Installer for {system}"
    if "-Portable-" in name:
        return f"Portable copy for {system}"
    if name.endswith("-delta.nupkg"):
        return f"Automatic updates: small update for {system}"
    if name.endswith("-full.nupkg"):
        return f"Automatic updates: full update for {system}"
    return f"Automatic updates: list for {system}"


# A draft can only be found in the list of all releases.
releases = json.loads(subprocess.check_output(["gh", "api", f"repos/{repository}/releases"]))
release = next(item for item in releases if item["tag_name"] == tag)
for asset in release["assets"]:
    if text := label(asset["name"]):
        subprocess.check_call(["gh", "api", "--method", "PATCH", f"repos/{repository}/releases/assets/{asset['id']}", "-f", f"name={asset['name']}", "-f", f"label={text}", "--silent"])
        print(asset["name"], "->", text)
