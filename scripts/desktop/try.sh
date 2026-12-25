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

# As the button in Settings: look for it, load it, end, put it in place, start it.
python3 -m http.server 8123 --bind 127.0.0.1 --directory "$newer" > /dev/null 2>&1 &
server=$!
sleep 1
"$program" --check-update --update-source http://127.0.0.1:8123 "$guide" || { cat "$data/logs/check.txt"; exit 1; }
cat "$data/logs/check.txt"
grep -q "update $version" "$data/logs/check.txt" || { echo "It did not find $version." >&2; exit 1; }
for _ in $(seq 60); do running && break; sleep 1; done
sleep 8
look 2-after-the-update
running || { echo "It did not start again after the update." >&2; exit 1; }
pkill -x OddPDFs || true
ended
"$program" --check-update --update-source http://127.0.0.1:8123 "$guide" && { echo "It wants the same update again." >&2; exit 1; }
grep -q "update none" "$data/logs/check.txt" || { cat "$data/logs/check.txt"; exit 1; }
kill $server
echo "Installed, started, updated to $version."
