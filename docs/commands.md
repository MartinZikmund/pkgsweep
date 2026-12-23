# Commands

Every command accepts `--json` ([JSON output](json.md)) and `--help`.

## `pkgsweep status`

Shows how big each cache is and how much can go. It never deletes anything.

## `pkgsweep clean`

Shows what can be deleted, then asks. If nobody can answer, for example in a script, it only shows the preview.

| Option | Meaning |
|---|---|
| `--yes`, `-y` | Delete without asking. This never turns off a safety rule. |
| `--days 30` | Projects and packages used in the last N days count as used. The default is 30. |
| `--free 20GB` | Stop once this much is freed. Units are `B`, `KB`, `MB`, `GB` and `TB`. |
| `--only nuget,npm` | Clean only some caches. |
| `--all` | List every package, not just the 20 largest. |
| `--include-protected` | Also clean NuGet packages that [may not be downloadable again](how-it-decides.md#which-packages-cant-be-downloaded-again). The other rules still apply. Scheduled cleanups never do this. |

With `--free`, pkgsweep starts with what costs you the least:

1. Whatever an interrupted cleanup left behind
2. NuGet's old downloads
3. npm's old downloads
4. The packages and `npx` tools that weren't used for the longest time
5. With `--include-protected`, packages that may not be downloadable again

Only one cleanup can delete at a time. A second one stops with an error. Previews always work.

## `pkgsweep roots`

Roots are the folders pkgsweep searches for your projects.

| Command | Meaning |
|---|---|
| `pkgsweep roots add ~/dev ~/work` | Search these folders from now on, at any depth |
| `pkgsweep roots remove ~/work` | Stop searching a folder. The folder itself isn't touched. |
| `pkgsweep roots list` | Show the folders and how many projects they hold |
| `pkgsweep roots scan` | Search all folders now |

The first time you run `pkgsweep clean` in a terminal, it suggests folders from the recent projects of Visual Studio and VS Code. Rider should work too, but that's [not tested yet](https://github.com/MartinZikmund/pkgsweep/issues).

## `pkgsweep schedule`

Cleans regularly in the background, with the same rules as `pkgsweep clean --yes`. It's off until you turn it on.

| Command | Meaning |
|---|---|
| `pkgsweep schedule daily` | Clean every day at noon |
| `pkgsweep schedule weekly` | Clean every Monday at noon |
| `pkgsweep schedule monthly` | Clean on the first day of each month at noon |
| `pkgsweep schedule status` | Show the current schedule |
| `pkgsweep schedule off` | Stop the scheduled cleanup |

Add `--when-free-below 50GB` to clean only when a drive with a cache has less free space than that.

pkgsweep uses the scheduler of your system and runs as you, never as administrator:

| System | Scheduler | If the computer was off or asleep at noon |
|---|---|---|
| Windows | Task Scheduler | Runs later |
| macOS | launchd | Runs after sleep, but not if the Mac was off |
| Linux | systemd | Runs later |
| Linux without systemd | cron | Waits for the next date |

On Windows, macOS and Linux with systemd, it runs only while you're logged in.

Each run writes what it deleted and why to `schedule.log` in [pkgsweep's data folder](#where-pkgsweep-keeps-its-data). If you move pkgsweep to another folder, set the schedule again. Updating it with `dotnet tool update` is fine.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Success, including "nothing to clean" |
| 1 | Failed |
| 2 | Wrong arguments |
| 3 | Finished, but some items were skipped, or `--free` wasn't reached |

## Where pkgsweep keeps its data

The roots and the projects it found are in `projects.json`, and the schedule is in `schedule.json`:

| System | Folder |
|---|---|
| Windows | `%LOCALAPPDATA%\pkgsweep` |
| macOS | `~/Library/Application Support/pkgsweep` |
| Linux | `~/.local/share/pkgsweep`, or `$XDG_DATA_HOME/pkgsweep` |

You can delete this folder at any time, but turn off the schedule first. You then have to add your roots again. pkgsweep sends no data anywhere and never uses the network.
