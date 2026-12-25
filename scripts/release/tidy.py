"""Names the packages for updates, and leaves only this version in the list of them.

tidy.py <folder> <system> <version>
"""
import json
import os
import sys

folder, rid, version = sys.argv[1:]
listing = os.path.join(folder, f"releases.{rid}.json")
with open(listing, encoding="utf-8-sig") as file:
    releases = json.load(file)

kept = []
for asset in releases["Assets"]:
    # An older release is only there to compare with. The workflow uploads by name, so its package may stay.
    if asset["Version"] != version:
        continue
    name = f"OddPDFs-Update-{version}-{rid}-{asset['Type'].lower()}.nupkg"
    if asset["FileName"] != name:
        os.replace(os.path.join(folder, asset["FileName"]), os.path.join(folder, name))
    asset["FileName"] = name
    kept.append(asset)

if not any(asset["Type"] == "Full" for asset in kept):
    sys.exit(f"There is no package of {version} in {listing}.")
releases["Assets"] = kept
with open(listing, "w", encoding="utf-8", newline="\n") as file:
    json.dump(releases, file, separators=(",", ":"))
