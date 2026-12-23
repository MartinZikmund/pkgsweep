#!/usr/bin/env bash
# Tries the main commands against the real caches of this machine, without deleting anything.
# Usage: try-pkgsweep.sh <pkgsweep>
set -euo pipefail
pkgsweep=$1

"$pkgsweep" --version
"$pkgsweep" status
npm cache add is-odd@3.0.1
"$pkgsweep" status | grep -A 1 '^npm cache'
"$pkgsweep" roots add .
"$pkgsweep" clean
"$pkgsweep" roots list | tee roots.txt
grep -E '^[1-9][0-9]* projects' roots.txt
"$pkgsweep" status --json | node -e "const s = JSON.parse(require('fs').readFileSync(0)); console.log(s.version, s.caches.map(c => c.name).join())"
"$pkgsweep" clean --json --free 1MB | node -e "const c = JSON.parse(require('fs').readFileSync(0)); if (c.deleted) process.exit(1)"
