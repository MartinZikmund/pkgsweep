# JSON output

Add `--json` to any command. Standard output then holds only one line of JSON, and messages go to standard error. pkgsweep never asks a question in this mode, and `clean` still deletes only with `--yes`.

If a command fails, standard output stays empty. Check the [exit code](commands.md#exit-codes) first.

`version` is the version of the format, currently 1. It goes up when a change could break a script. New fields can appear without a new version. Fields that don't apply are left out. All sizes are in bytes.

## `pkgsweep status --json`

```json
{
  "version": 1,
  "worthCleaning": true,
  "removableBytes": 21223235174,
  "knowsProjects": true,
  "caches": [
    {
      "name": "nuget-packages",
      "folder": "/home/me/.nuget/packages",
      "sizeBytes": 48886463037,
      "removableBytes": 18415266709,
      "removableItems": 816,
      "protectedItems": 313,
      "leftoverBytes": 7376584835,
      "accessTimesRecorded": true
    },
    {
      "name": "uv",
      "folder": "/home/me/.cache/uv",
      "sizeBytes": 433586176,
      "howToClean": "Run 'uv cache prune' to clean it."
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `worthCleaning` | At least 1 GB can go |
| `removableBytes` | What `clean` would delete |
| `knowsProjects` | Whether pkgsweep knows what your projects need. If false, it goes by version and age only. |
| `caches` | One entry per cache, see [below](#caches) |

## `pkgsweep clean --json`

```json
{
  "version": 1,
  "deleted": false,
  "removableBytes": 785278566,
  "freedBytes": 0,
  "skippedItems": 0,
  "requestedBytes": 524288000,
  "knowsProjects": true,
  "caches": [
    {
      "name": "nuget-packages",
      "folder": "/home/me/.nuget/packages",
      "removableBytes": 785278566,
      "removableItems": 1,
      "protectedItems": 313,
      "accessTimesRecorded": true,
      "items": [
        {
          "name": "uno.ui.hotdesign",
          "version": "1.20.485",
          "sizeBytes": 785278566,
          "lastUsed": "2026-10-02T08:15:30+00:00",
          "reason": "not-needed"
        }
      ]
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `deleted` | False for a preview, or when there was nothing to clean |
| `removableBytes` | What was planned, limited by `--free` |
| `freedBytes` | What was really deleted |
| `skippedItems` | What stayed because it was in use, or because the drive was too slow |
| `requestedBytes` | The value of `--free` |
| `knowsProjects` | As above. Left out with `--only npm`, because npm's rules don't depend on projects. |

## Caches

| Field | Meaning |
|---|---|
| `name` | `nuget-packages`, `nuget-http-cache`, `npm`, `gradle`, `maven`, `go-modules`, `go-builds`, `cargo`, `pnpm` or `uv` |
| `folder` | Where it is |
| `sizeBytes` | The size of the whole cache, only in `status` |
| `removableBytes`, `removableItems` | What can go. Missing for caches pkgsweep only measures. |
| `protectedItems` | Packages that stay because they may not be downloadable again |
| `leftoverBytes` | What an interrupted cleanup left behind. Part of `removableBytes`, but not of `removableItems`. |
| `accessTimesRecorded` | If false, `lastUsed` means "installed" |
| `howToClean` | How to clean a cache that pkgsweep only measures |
| `items` | The 20 largest packages or `npx` tools, or all of them with `--all`. Only in `clean`. Downloads are counted, not listed. |

Each item has a `name`, a `version` (not for `npx` tools), `sizeBytes`, `lastUsed` and a `reason`. With `--include-protected`, packages that may not be downloadable again also have `"protected": true`.

| Reason | Meaning |
|---|---|
| `not-needed` | Projects use this package, but no active one needs this version |
| `old-version` | No project mentions this package, and there's a newer version |
| `not-used-recently` | An `npx` tool that wasn't used for a while |

## `pkgsweep roots --json`

All `roots` commands return the list as it is afterwards.

```json
{
  "version": 1,
  "roots": ["/home/me/dev"],
  "projects": 1650,
  "activeProjects": 304,
  "lastSearch": "2026-12-23T19:15:47+00:00"
}
```

Without any roots, `suggestedRoots` lists folders that probably hold projects.

## `pkgsweep schedule --json`

All `schedule` commands return the schedule as it is afterwards.

```json
{
  "version": 1,
  "active": true,
  "frequency": "weekly",
  "whenFreeBelowBytes": 53687091200,
  "scheduler": "systemd",
  "logFile": "/home/me/.local/share/pkgsweep/schedule.log"
}
```

`active` is false when nothing is scheduled. If there's still a `frequency`, the schedule was set up but is now missing from the system's scheduler, so it won't run.
