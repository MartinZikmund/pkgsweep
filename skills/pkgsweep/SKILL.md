---
name: pkgsweep
description: Free disk space by cleaning NuGet and npm package caches with the pkgsweep CLI, without deleting packages that active projects need. Use when a disk is full or low on space, a build or restore fails with "No space left on device" or "There is not enough space on the disk", or the user asks to clean package caches.
---

# pkgsweep

Cleans the shared NuGet and npm caches. It never touches project folders such as `node_modules`, `bin` or `obj`.

## Steps

1. **Check:** `pkgsweep status --json`. This never deletes anything. If `worthCleaning` is false, less than 1 GB can go, so tell the user that package caches aren't the problem.
2. **Know the projects:** if `knowsProjects` is false, run `pkgsweep roots list --json` and ask the user which of the `suggestedRoots` hold their projects. Add them with `pkgsweep roots add <folder>`. Without this, pkgsweep keeps only the latest versions, and older versions a project needs have to be downloaded again.
3. **Preview:** `pkgsweep clean --json`. Tell the user how much would go.
4. **Delete:** add `--yes`, but only if the user asked for a cleanup or agreed to the preview. To free only what's needed, add `--free 20GB`.

Prefer to run step 4 while no build or restore is running.

## Options for `clean`

| Option | Meaning |
|---|---|
| `--yes` | Delete. Without it, `clean` is only a preview. |
| `--free 20GB` | Stop once this much is freed. Downloads go first, then the least recently used packages. |
| `--only npm` | Clean only `nuget` or `npm`. |
| `--days 30` | How recently a project or package must have been used to stay. |
| `--all` | List every item in `items`, not just the 20 largest. The list can be long. |

Never use `--include-protected` on your own. It deletes packages that may be gone for good, so the user has to ask for exactly that after seeing the preview.

## Cleaning regularly

If caches keep filling the disk, suggest a schedule. Turn it on only when the user agrees, because it deletes without asking from then on:

- `pkgsweep schedule weekly --when-free-below 50GB --json` cleans every Monday, if a drive has less than 50 GB free. `daily` and `monthly` work too.
- `pkgsweep schedule status --json` shows the current schedule, and `pkgsweep schedule off` stops it.

## Reading the result

Standard output holds only JSON. Messages go to standard error. `version` is 1 and goes up when the format changes in a way that could break you.

- `removableBytes`: what can go. `freedBytes`: what was really deleted.
- `skippedItems`: what stayed because it was in use, or because the drive was too slow.
- `leftoverBytes`: what an interrupted cleanup left behind. The next cleanup removes it.
- `items[].reason`: `not-needed` (no active project needs this version), `old-version` (no project mentions the package, and a newer version exists) or `not-used-recently` (a tool installed by `npx`).
- `accessTimesRecorded`: when false, the drive doesn't record when files are read, so `lastUsed` means "installed".
- `howToClean`: for caches pkgsweep only measures. Suggest it to the user, don't run it unasked.

| Exit code | Meaning |
|---|---|
| 0 | Success, including "nothing to clean" |
| 1 | Failed, for example because another cleanup is running. Nothing was deleted if the message says so. |
| 2 | Wrong arguments |
| 3 | Finished, but some items were skipped, or `--free` wasn't reached |

Deleted packages come back with the next `dotnet restore` or `npm install`, which needs a network connection.
