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
  window=$(swift -e "
    import CoreGraphics
    for window in CGWindowListCopyWindowInfo([.optionOnScreenOnly], kCGNullWindowID) as! [[String: Any]]
    where window[\"kCGWindowOwnerPID\"] as! Int == $app && window[\"kCGWindowName\"] as? String == \"pkgsweep\" {
      print(window[\"kCGWindowNumber\"]!)
    }")
  # Only this window, because a system dialog may cover it
  screencapture -x -o -l "${window:?There is no window}" "$3/1-start.png"
fi
kill -0 $app
echo "Memory: $(($(ps -o rss= -p $app) / 1024)) MB"
