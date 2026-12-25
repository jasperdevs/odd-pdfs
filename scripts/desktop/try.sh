#!/usr/bin/env bash
# Starts the packaged OddPDFs as somebody new would, opens a file, updates it and starts it again. For the machines of
# GitHub, which have nobody's files.
#
#   scripts/desktop/try.sh <program> <folder with a newer version> <its version> <folder for pictures>
set -euo pipefail

program=$1 newer=$(cd "$2" && pwd) version=$3
mkdir -p "$4"
pictures=$(cd "$4" && pwd)
guide="$PWD/samples/Garden guide.pdf"
[ "$(uname)" = Darwin ] && data="$HOME/Library/Application Support/OddPDFs" || data=${XDG_CONFIG_HOME:-$HOME/.config}/OddPDFs
if [ -e "$data" ]; then echo "OddPDFs is already in use here: $data" >&2; exit 1; fi

look() { if [ "$(uname)" = Darwin ]; then screencapture -x "$pictures/$1.png"; else import -window root "$pictures/$1.png"; fi; }
running() { pgrep -x OddPDFs > /dev/null; }
ended() { for _ in $(seq 60); do running || return 0; sleep 1; done; echo "OddPDFs did not end." >&2; exit 1; }

"$program" > "$pictures/app.log" 2>&1 &
sleep 10
look 1-first-start
running || { echo "OddPDFs closed at the first start." >&2; cat "$pictures/app.log" >&2; exit 1; }
pkill -x OddPDFs || true
ended

for n in 1 2 3; do
    "$program" --check "$guide"
    echo "Start $n: $(tr '\n' ' ' < "$data/logs/check.txt")"
done
grep -q "can_update True" "$data/logs/check.txt" || { echo "It does not know that it can update itself." >&2; exit 1; }

# As somebody who is through with the welcome. Before that, nothing of theirs changes.
python3 - "$data/settings.json" <<'END'
import json, os, sys
settings = json.load(open(sys.argv[1])) if os.path.exists(sys.argv[1]) else {}
json.dump({**settings, "IsSetUp": True}, open(sys.argv[1], "w"))
END
"$program" >> "$pictures/app.log" 2>&1 &
sleep 8
look 2-second-start
pkill -x OddPDFs || true
ended

# The command. An AppImage links it when it starts. A Mac asks first, because it changes ~/.zprofile.
link=$HOME/.local/bin/oddpdfs
if [ "$(uname)" = Darwin ]; then
    if [ -e "$link" ] && ! grep -qs '/.local/bin' "$HOME/.zprofile"; then echo "It put the command there without asking." >&2; exit 1; fi
    "$program" --terminal settings use-in-terminal on
    zsh -l -c 'oddpdfs --version'
fi
[ -L "$link" ] || { echo "There is no link to the command." >&2; exit 1; }
work=$(mktemp -d)
export PATH="$HOME/.local/bin:$PATH"
time env -u DISPLAY oddpdfs info "$guide"
oddpdfs extract "$guide" --pages 2 -o - | oddpdfs info - --json | grep '"pages":1'
oddpdfs sign "$guide" --text "Jane Doe" --at 100,600 -o "$work/signed.pdf"
oddpdfs write "$guide" --text "Größe" --at 100,100 -o "$work/written.pdf"
oddpdfs text "$work/written.pdf" --pages 1 > /dev/null
oddpdfs find nothing-like-this "$guide" && { echo "It found what is not there." >&2; exit 1; }
oddpdfs settings name "Jane Doe"
grep -q "Jane Doe" "$data/settings.json" || { echo "The command has other settings than the window." >&2; exit 1; }
oddpdfs open "$guide"
for _ in $(seq 20); do running && break; sleep 1; done
running || { echo "The command did not open the window." >&2; exit 1; }
sleep 4
pkill -x OddPDFs || true
ended
oddpdfs settings use-in-terminal off
[ ! -e "$link" ] || { echo "The link is still there after the switch." >&2; exit 1; }

# As the button in Settings: look for it, load it, end, put it in place, start it.
python3 -m http.server 8123 --bind 127.0.0.1 --directory "$newer" > /dev/null 2>&1 &
server=$!
# On a Mac it can take some seconds until it answers.
for _ in $(seq 60); do curl -sf -o /dev/null http://127.0.0.1:8123/ && break; sleep 1; done
"$program" --check-update --update-source http://127.0.0.1:8123 "$guide" || { cat "$data/logs/check.txt"; exit 1; }
cat "$data/logs/check.txt"
grep -q "update $version" "$data/logs/check.txt" || { echo "It did not find $version." >&2; exit 1; }
for _ in $(seq 60); do running && break; sleep 1; done
sleep 8
look 3-after-the-update
running || { echo "It did not start again after the update." >&2; exit 1; }
pkill -x OddPDFs || true
ended
"$program" --check-update --update-source http://127.0.0.1:8123 "$guide" && { echo "It wants the same update again." >&2; exit 1; }
grep -q "update none" "$data/logs/check.txt" || { cat "$data/logs/check.txt"; exit 1; }
kill $server
echo "Installed, started, updated to $version."
