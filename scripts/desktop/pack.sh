#!/usr/bin/env bash
# Builds OddPDFs for Linux or macOS and makes what people download, and the files automatic updates use.
#
#   scripts/desktop/pack.sh linux-x64|linux-arm64|osx-arm64|osx-x64 <folder for the result>
#
# Linux packages can be made on every system, those for macOS only on a Mac. Needs the .NET SDK and
# "dotnet tool install -g vpk --version 0.0.1298". VERSION=1.2.3 makes a package that says it is that version, which the
# test of updates needs.
#
# Without a certificate a Mac asks people to allow OddPDFs in System Settings. To sign, set MAC_SIGN_APP to the name of
# the "Developer ID Application" certificate and MAC_NOTARY_PROFILE to a notarytool profile, and MAC_KEYCHAIN when they
# are not in the usual keychain.
set -euo pipefail

rid=${1:?which system: linux-x64, linux-arm64, osx-arm64 or osx-x64}
cd "$(dirname "$0")/../.."
out=${2:-artifacts/$rid}
version=${VERSION:-$(sed -n 's:.*<Version>\(.*\)</Version>.*:\1:p' Directory.Build.props | head -1)}
processor=${rid#*-}
build=artifacts/build-$rid
work=$build/$version

mkdir -p "$out" "$work"
[ -d "$build/publish" ] || dotnet publish src/OddPdfs.Desktop -c Release -r "$rid" --self-contained -o "$build/publish"
# Not needed to run it.
find "$build/publish" \( -name '*.pdb' -o -name '*.xml' -o -name '*.dbg' \) -type f -delete
# The licenses of everything in the package go with it.
cp LICENSE THIRD-PARTY-NOTICES.md "$build/publish/"

options=(--packId JasperDevs.OddPDFs --packVersion "$version" --packTitle OddPDFs --packAuthors jasperdevs --mainExe OddPDFs
    --channel "$rid" --runtime "$rid" --releaseNotes docs/CHANGELOG.md --outputDir "$out")

case $rid in
linux-*)
    vpk '[linux]' pack "${options[@]}" --packDir "$build/publish" --icon src/OddPdfs/Assets/oddpdfs.png --categories 'Office;Viewer'
    mv "$out"/*.AppImage "$out/App-OddPDFs-Linux-$processor.AppImage"
    ;;
osx-*)
    app=$work/OddPDFs.app
    mkdir -p "$app/Contents/MacOS" "$app/Contents/Resources"
    cp -R "$build/publish/." "$app/Contents/MacOS/"
    # macOS gives its newest look only to programs that say they were made for it. This number is where it looks.
    vtool -set-build-version macos 12.0 26.0 -replace -output "$app/Contents/MacOS/OddPDFs" "$app/Contents/MacOS/OddPDFs"
    cp src/OddPdfs/Assets/oddpdfs.icns "$app/Contents/Resources/"
    sed "s/@VERSION@/$version/" scripts/desktop/Info.plist > "$app/Contents/Info.plist"
    # "-" signs without a certificate, so that the program runs under the same rules everywhere.
    options+=(--noInst --signAppIdentity "${MAC_SIGN_APP:--}" --signEntitlements scripts/desktop/OddPDFs.entitlements)
    [ -z "${MAC_NOTARY_PROFILE:-}" ] || options+=(--notaryProfile "$MAC_NOTARY_PROFILE")
    [ -z "${MAC_KEYCHAIN:-}" ] || options+=(--keychain "$MAC_KEYCHAIN")
    vpk pack "${options[@]}" --packDir "$app"

    # The download: a disk image with OddPDFs and the Applications folder to drag it to.
    image=$out/App-OddPDFs-Mac-$processor.dmg
    mkdir "$work/image"
    mv "$out"/*-Portable.zip "$work/portable.zip"
    ditto -x -k "$work/portable.zip" "$work/image"
    ln -s /Applications "$work/image/Applications"
    # Now and then macOS still looks through the new files and says "Resource busy". It works a little later.
    for try in 1 2 3 4 5; do
        hdiutil create -volname OddPDFs -srcfolder "$work/image" -fs HFS+ -format ULFO -ov "$image" && break
        [ "$try" -lt 5 ] || exit 1
        sleep $((try * 5))
    done
    if [ -n "${MAC_SIGN_APP:-}" ]; then
        codesign --sign "$MAC_SIGN_APP" --timestamp ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"} "$image"
    fi
    if [ -n "${MAC_NOTARY_PROFILE:-}" ]; then
        xcrun notarytool submit "$image" --wait --keychain-profile "$MAC_NOTARY_PROFILE" ${MAC_KEYCHAIN:+--keychain "$MAC_KEYCHAIN"}
        xcrun stapler staple "$image"
    fi
    ;;
*)
    echo "OddPDFs has no package for $rid here." >&2
    exit 1
    ;;
esac
python3 scripts/release/tidy.py "$out" "$rid" "$version"
ls -l "$out"
