#!/usr/bin/env bash
# Starts the desktop app on Linux or macOS and checks that it shows a window.
# Usage: try-app.sh <app> <folder with made-up caches> <folder for screenshots>
set -euo pipefail
mkdir -p "$3"

"$1" --root "$2" &
app=$!
trap 'kill $app 2> /dev/null || true' EXIT
if [ "$(uname)" = Linux ]; then
  timeout 30 xdotool search --sync --onlyvisible --name '^pkgsweep$'
  sleep 5
  import -window root "$3/1-start.png"
else
  sleep 10
  screencapture -x "$3/1-start.png"
  # Prints the names of the app's windows
  osascript -e "tell application \"System Events\" to get name of windows of (first process whose unix id is $app)"
fi
kill -0 $app
echo "Memory: $(($(ps -o rss= -p $app) / 1024)) MB"
