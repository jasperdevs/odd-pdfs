#!/usr/bin/env bash
# Starts the real app with files, and fails if it doesn't open them.
# check-app.sh <program> <folder for its data> <files>...
set -u
program=$1 data=$2
shift 2
mkdir -p "$data"
"$program" --check --data "$data" "$@"
code=$?
cat "$data"/logs/check.txt || true
if [ -f "$data/logs/check.txt" ] && [ $code -eq 0 ]; then echo "The app opened everything."; else
  echo "The app ended with $code."; ls -R "$data" | head -40; tail -n 60 "$data"/logs/*.log 2>/dev/null; exit 1
fi
