# pkgsweep v1 design

Status: approved for v1

pkgsweep cleans package caches without deleting packages you still use. It runs on Windows, macOS and Linux, works for people, scripts and AI agents, and aims to be the fastest tool of its kind.

## Scope

| | v1 | Later |
|---|---|---|
| NuGet global packages and HTTP cache | Clean | |
| npm cache | Clean | |
| Gradle, Cargo, uv, pnpm, Maven, Go | Report size and the official cleanup command | One issue each |
| `node_modules`, `bin`, `obj` | | Issue #1 |
| Desktop app (Uno Platform + WinUI) | | Issue #2, see [App](#app) |
| MCP server | | Issue #3 |

## Safety rules

These apply to every command, person, script, agent and schedule.

1. **Preview is the default.** Nothing is deleted without `--yes`, or a "yes" typed in a terminal.
2. **`--yes` only confirms.** It never turns off a rule below. Removing protected packages takes `--include-protected`, which scheduled runs refuse.
3. **Keep what can't be downloaded again.** NuGet records each package's source in `.nupkg.metadata`. Packages from a local folder, or with no recorded source, are protected.
4. **Only touch known cache layouts.** If a folder doesn't look like the cache we expect, skip it and say so. Never follow symlinks or junctions out of the cache.
5. **When in doubt, keep.** An unreadable project or metadata file protects packages; it never makes them removable.

## NuGet rules

### Global packages

A package version is removable when all of these are true:

- No active project references it.
- It wasn't used in the last 7 days.
- It isn't protected by rule 3.

Projects also need the MSBuild SDKs and tools pinned in `global.json`, `dotnet-tools.json`, `Directory.Build.props`, `Directory.Build.targets` and the project file itself.

A project is **active** if its project file, restore output or build output changed in the last 30 days (`--days`).

Some packages are used without any project listing them, such as SDK packs, MSBuild SDKs and tools. So if no known project references any version of a package, the **fallback rule** decides:

> Keep the latest stable version, any newer preview, and everything used in the last 30 days.

The same fallback rule covers the whole cache when pkgsweep doesn't know any projects. The output always states which rule removed a package.

It also covers the whole cache while an active project can't be read, because that project might need anything. A failed restore still lists the packages it found, so it doesn't count as unreadable.

"Used" means the last time any file in the package was read, or `.nupkg.metadata` was written. The metadata file alone isn't enough, because a build that skips restore only reads the libraries. Some systems don't record access times. pkgsweep detects that and says the fallback rule is less precise there.

### HTTP cache

NuGet reuses these files for 30 minutes by default. Everything older than 24 hours is removable.

### Which folders

`NUGET_PACKAGES`, then `globalPackagesFolder` from NuGet config, then the default folder. If the setting was changed at some point, the old default folder is often still there, so pkgsweep checks it as well.

## npm rules

- Remove cache entries older than 30 days, plus content no remaining entry points to.
- Keep content without an entry for a day, because npm writes content before the entry that points to it.
- Remove `_npx` installs not used in the last 30 days. If the drive doesn't record access times, they stay: tools such as MCP servers run from there, and pkgsweep can't tell which ones are in use.
- If npm uses a cache format pkgsweep doesn't know, leave the downloads alone and say so.

npm records when an entry was stored, not when it was last used. The worst case is one extra download, because projects have their own copies in `node_modules` and npm repairs missing cache entries itself.

## Finding projects

- **First interactive run:** suggest folders from the recent lists of Visual Studio, VS Code and Rider, plus git worktrees of those repos. The user confirms or edits the list.
- **Unattended:** never ask. Use the saved list, or the fallback rule if there isn't one.
- **Managing the list:** `pkgsweep roots add|remove|list|scan`.

Searching whole drives takes minutes, so pkgsweep remembers every project it finds:

- Known projects are rechecked on every run. This is one small file per project, `obj/project.nuget.cache`, which lists every package the project needs.
- The search for new projects runs again before a cleanup if the last one is more than 7 days old. That matches the 7-day rule above, so a project created since the last search is still covered by the recent use of its packages. If the system doesn't record access times, that protection is missing, so pkgsweep searches before every cleanup instead, unless the last search is less than 10 minutes old. That way, a preview followed by `--yes` searches only once.
- If a root is unavailable, such as an unplugged drive, its last known references still count, and the output says so.

## Commands

```
pkgsweep status
pkgsweep clean [--yes] [--days 30] [--free 20GB] [--only nuget,npm] [--include-protected]
pkgsweep roots add|remove|list|scan
pkgsweep schedule daily|weekly|monthly|off|status [--when-free-below 50GB]
```

`--free` stops once enough space is freed. It removes the stale HTTP cache first because that costs nothing, then npm's old downloads, then the least recently used packages and `npx` tools.

### For scripts and AI agents

- `--json` on every command. Standard output contains only JSON, and messages go to standard error. The format has a version number.
- Without a terminal, or with `--json`, pkgsweep never prompts.
- `status --json` says whether a cleanup is worth running, which means that at least 1 GB can go.
- The repo includes a short skill file that explains when to run pkgsweep and how to read the result.

| Exit code | Meaning |
|---|---|
| 0 | Success, including "nothing to clean" |
| 1 | Failed |
| 2 | Wrong arguments |
| 3 | Finished, but some items were skipped or `--free` wasn't reached |

## Deleting

Several packages at a time, each in three steps:

1. Check the package's last use again, in case a build started in the meantime.
2. Rename the version folder into a trash folder on the same drive. The package disappears in one step, so NuGet never sees half a package.
3. Delete it from the trash. If the process is killed, the next run finishes the job.

A cleanup that's stopped finishes the packages it's working on, and the rest stay in the cache.

On Windows the rename fails if any file in the folder is open, so packages used by a running build are skipped and reported. macOS and Linux allow the rename, and there step 1 and the 7-day rule are the protection.

Only one cleanup runs at a time.

## Speed

- **Decide first, measure later.** Choosing what to remove needs one small file per package version. Only removable packages have to be measured.
- **Remember sizes.** A package version doesn't change once it's extracted, so its size is measured once.
- **Work in parallel**, at most eight disk operations at once. More is hardly faster and slows down other programs.
- **Back off when the drive struggles.** Between packages, pkgsweep checks how fast the drive accepts a small write. It pauses while that takes over a second, and stops after a minute of pauses. The next run finishes the job.
- **Prove it.** A benchmark creates a test cache with 5,000 package versions and 200,000 files, and compares pkgsweep with NuGetCleaner and dotnet-nuget-gc. Results go in the README, including any we lose.

## Scheduling

Opt-in with `pkgsweep schedule daily|weekly|monthly`, at noon. Uses Task Scheduler on Windows, launchd on macOS, and systemd user timers on Linux, or cron without systemd. Runs as the current user, never as administrator. Each run writes a short log of what it deleted and why.

- A scheduled run follows the same rules as `clean --yes`, and the same lock.
- Without saved settings it deletes nothing, so a leftover task can't clean by surprise.
- `--when-free-below 50GB` skips the run while every drive with a cache has enough space.
- The scheduler starts pkgsweep at the path it had when the schedule was set. For an installed .NET tool, that's the tool's command, because the path behind it changes with every update. With `dnx`, pkgsweep runs from the NuGet cache itself, so it asks to be installed first.

## Code

| Project | Contents |
|---|---|
| `PkgSweep.Core` | Scanning, rules, deletion. No console output or prompts. Reports progress, supports cancellation, and separates planning from deleting, so the app can use it directly. |
| `PkgSweep.App.ViewModels` | What the app shows and does, without any UI, so it's covered by the tests |
| `PkgSweep.App` | The desktop app's pages |
| `PkgSweep.Cli` | Commands and output |
| `PkgSweep.Tests` | Rules and deletion, tested against real temporary folders |
| `PkgSweep.Benchmarks` | The comparison above |

- C# on .NET 11, Native AOT, `System.CommandLine`.
- Every package manager implements the same small interface: find caches, report size, list removable items with a reason. Deletion is shared.
- Settings and remembered data live in separate files in the usual per-user folders. Deleting the remembered data is always safe.
- No telemetry and no network access.

## App

An optional desktop app for Windows, macOS and Linux, built with Uno Platform and WinUI. It uses the core library directly, so it follows the same rules and safety checks as the command line, and shares its project list and its lock.

- **Cleanup** shows what can go, why, and how much stays. Everything is selected at first, and the user can keep a whole group. Nothing is deleted without a confirmation.
- **Projects** manages the folders that are searched for projects.
- A preview older than ten minutes is refreshed before the confirmation, because a project may need a package by now.
- The storage bar has one strong color, for what can go. Everything that stays is a shade of gray, told apart by brightness and labels, so it works for color-blind users too.
- It has no settings for the 30 days and for packages that always stay. Those remain in the command line.

To try it without touching the real caches, start it with `--root <folder>`. All caches and settings then live in that folder. `--light` forces the light theme. `.github/scripts/demo-caches.py <folder>` fills a folder with made-up caches.

The downloads contain .NET, so users don't need to install it. They aren't native builds like the command line, although that works and would be smaller:

- Uno Platform's accessibility on Windows doesn't work in a native build, so a screen reader finds nothing.
- Bindings can fail without an error. In a test, all groups looked deselected although they were selected.
- A native build starts at most 0.25 seconds faster. On Windows x64, there was no difference.

On macOS, `.github/scripts/create-mac-app.sh` creates the app bundle. Uno Platform can do that too, but its bundles don't start with .NET 11 yet.

## Shipping

- A .NET tool with a native build per platform, and downloads on GitHub Releases: Windows, macOS and Linux, on x64 and Arm64.
- The app has its own downloads, so the command line stays small.
- Winget, Homebrew and an npm wrapper come after v1.

## Build order

1. NuGet `status` and `clean` with the fallback rule, plus the benchmark
2. Project list and the active-project rule
3. npm, and size reports for the rest
4. `--json` format, `--free` and the skill file
5. Scheduling (moves to v1.1 if v1 gets too big)
6. Packaging and release

## Confirmed with tests

- `project.nuget.cache` also lists packages the SDK downloads itself, such as runtime packs. None of 487 were missing.
- Restoring a new project updates the last access time of `.nupkg.metadata` for packages that were already in the cache.
- A restore brings removed packages back, even for a project that was up to date.
- The recent-project files of Visual Studio and VS Code can be read without extra native libraries.
- npm's own `npm cache verify` finds no problems after a cleanup, and npm downloads missing content again.

## Still to confirm

- The format of Rider's `recentSolutions.xml`. If pkgsweep can't read it, it only makes fewer suggestions.
