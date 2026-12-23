#!/usr/bin/env bash
# Schedules a real cleanup, lets the system's own scheduler start it, and turns it off again.
# Usage: try-schedule.sh <pkgsweep> <expected scheduler>
set -euo pipefail
pkgsweep=$1
expected=$2

"$pkgsweep" schedule daily
"$pkgsweep" schedule weekly --when-free-below 100TB
"$pkgsweep" schedule status | tee status.txt
grep -q "runs weekly at noon with $expected" status.txt
log=$("$pkgsweep" schedule status --json | node -e "const s = JSON.parse(require('fs').readFileSync(0)); if (!s.active) process.exit(1); console.log(s.logFile)")
rm -f "$log"

case $expected in
  "Task Scheduler") MSYS_NO_PATHCONV=1 schtasks /Run /TN pkgsweep ;;
  launchd) launchctl kickstart "gui/$(id -u)/io.github.martinzikmund.pkgsweep" ;;
  systemd) systemctl --user list-timers pkgsweep.timer; systemctl --user start pkgsweep.service ;;
  cron) crontab -l; crontab -l | grep '# pkgsweep$' | cut -d ' ' -f 6- | sh ;;
esac

for _ in $(seq 60); do
  if [ -f "$log" ] && grep -qE '^(Freed|Nothing to clean)' "$log"; then break; fi
  sleep 1
done
tail -n 15 "$log"
grep -qE '^(Freed|Nothing to clean)' "$log"

"$pkgsweep" schedule off | grep 'No cleanup is scheduled'
if "$pkgsweep" schedule run; then echo "Ran without a schedule"; exit 1; fi
