<img src="assets/logo.svg" width="128" alt="pkgsweep logo: a broom sweeping up a package">

# pkgsweep

[![CI](https://github.com/MartinZikmund/pkgsweep/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/MartinZikmund/pkgsweep/actions/workflows/ci.yml)
[![NuGet](https://img.shields.io/nuget/v/pkgsweep.svg)](https://www.nuget.org/packages/pkgsweep)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

A fast command-line tool that cleans your NuGet and npm caches **without deleting the packages your projects still need**. It runs on Windows, macOS and Linux, on x64 and Arm64. Prefer a window to a terminal? There's [an app](#desktop-app) too.

## Why

Package caches grow forever. Most cleanup tools either wipe the whole cache or delete by age, so your next build downloads half of it again. pkgsweep looks at your projects first, and removes only what no active project needs.

```
$ pkgsweep clean
NuGet packages  /home/me/.nuget/packages
  9.9 GB in 815 versions no active project needs
    748.9 MB  uno.ui.hotdesign 1.20.485
    400.9 MB  uno.winui 6.7.135
    321.4 MB  magick.net-q16-anycpu 14.12.0
  ... and 812 more (--all lists them)
npm cache  /home/me/.npm
  2.6 GB in 7814 files that are old or that npm no longer lists
Total: 12.5 GB
Delete? [y/N]
```

*Shortened example.*

## What it cleans

| Cache | What pkgsweep does |
|---|---|
| NuGet packages | Removes versions no active project needs |
| NuGet downloads (HTTP cache) | Removes files older than a day, which NuGet doesn't reuse by default |
| npm downloads | Removes entries older than 30 days, and files npm no longer lists |
| Tools installed by `npx` | Removes tools not used in the last 30 days |
| Gradle, Maven, Go, Cargo, pnpm, uv | Shows the size and how to clean them |

It never touches project folders such as `node_modules`, `bin` or `obj`.

## Getting started

With the .NET SDK (10 or newer):

```
dotnet tool install -g pkgsweep
```

To try it without installing, run `dnx pkgsweep status`.

Without .NET, download `pkgsweep` for your system from the [latest release](https://github.com/MartinZikmund/pkgsweep/releases/latest). It's a single executable. The files called `pkgsweep-app` are the [desktop app](#desktop-app). The downloads aren't signed, so Windows and macOS may warn you the first time. On macOS, `xattr -d com.apple.quarantine pkgsweep` removes the block.

pkgsweep runs on Windows 10 and 11, macOS 14 or newer, and Linux distributions with glibc 2.34 or newer, such as Ubuntu 22.04, Debian 12 and RHEL 9. Alpine isn't supported yet.

Then:

```
pkgsweep roots add ~/dev   # say where your projects are, at any depth
pkgsweep status            # how big is each cache, and how much can go?
pkgsweep clean             # show what would be deleted, then ask
```

If you skip the first step, `clean` suggests folders based on your recent Visual Studio and VS Code projects.

More examples:

```
pkgsweep clean --yes               # delete without asking
pkgsweep clean --free 20GB --yes   # stop once 20 GB has been freed
pkgsweep clean --only npm          # only one package manager
pkgsweep clean --days 90           # keep more
pkgsweep schedule weekly           # clean every Monday in the background
```

All commands and options are in the [command reference](docs/commands.md).

## Desktop app

<img src="docs/images/app.png" width="700" alt="The pkgsweep app: 11.1 GB of 16.7 GB can go, in five groups with checkboxes, such as NuGet packages your projects don't need">

The app shows what can go and why, and deletes only what you leave selected. It follows the same rules as the command line and uses the same list of project folders. You can use one without the other.

Download `pkgsweep-app` for your system from the [latest release](https://github.com/MartinZikmund/pkgsweep/releases/latest) and unpack it. It includes .NET, so there's nothing else to install.

- **Windows:** start `pkgsweep-app.exe`. If Windows warns you, choose "More info", then "Run anyway".
- **macOS:** move `pkgsweep.app` to your Applications folder, then remove the block with `xattr -dr com.apple.quarantine /Applications/pkgsweep.app`.
- **Linux:** start `pkgsweep-app`. It needs a desktop with X11 or XWayland, and `libfontconfig`.

The warnings appear because the downloads aren't signed yet.

## Safe by default

- **Nothing is deleted without your "yes"**, typed in the terminal or given with `--yes`.
- **Packages your active projects need stay.** A project is active if it was changed, restored or built in the last 30 days.
- **Packages that may not be downloadable again stay**, such as those from a local folder.
- **When in doubt, it keeps.** An unreadable project or an unplugged drive never leads to more deletions.
- **It stays out of the way.** Packages that are in use are skipped, and pkgsweep pauses when your drive gets slow.

If pkgsweep removes a package you need later, the next `dotnet restore` or `npm install` downloads it again. [How pkgsweep decides](docs/how-it-decides.md) has all the rules.

## Speed

Deleting 4,500 of 5,000 package versions (200,000 files in the whole cache), median of 3 runs on GitHub's 4-core machines:

| | Tool | Preview | Delete |
|---|---|---|---|
| Windows | **pkgsweep** | **0.78 s** | **22.2 s** |
| | dotnet-nuget-gc | 1.14 s | 28.8 s |
| | NuGetCleaner | 7.71 s | 32.5 s |
| Linux | **pkgsweep** | **0.29 s** | **9.8 s** |
| | dotnet-nuget-gc | 0.75 s | 49.2 s |

These machines vary a lot: over four runs on Linux, pkgsweep deleted 2 to 5 times faster than dotnet-nuget-gc. The benchmark doesn't include the search for projects, which can take up to a minute on a drive with a million folders. pkgsweep remembers the result, so it doesn't search every time. You can [look at the benchmark](benchmarks/PkgSweep.Benchmarks) or [see its runs](https://github.com/MartinZikmund/pkgsweep/actions/workflows/benchmark.yml).

## Scripts and AI agents

Add `--json` to any command. Standard output then holds only JSON, and pkgsweep never asks a question.

```
pkgsweep status --json
pkgsweep clean --json --free 20GB
```

- [JSON output](docs/json.md) describes every field and the exit codes.
- The [pkgsweep skill](skills/pkgsweep/SKILL.md) teaches AI agents when to run it, how to read the result, and to delete only when you agreed.

## Documentation

- [Commands](docs/commands.md)
- [How pkgsweep decides](docs/how-it-decides.md)
- [JSON output](docs/json.md)
- [Troubleshooting](docs/troubleshooting.md)
- [v1 design](docs/design.md)

## What's next

There are plans for [an MCP server](https://github.com/MartinZikmund/pkgsweep/issues/3) and [more package managers](https://github.com/MartinZikmund/pkgsweep/issues?q=is%3Aissue+label%3Aecosystem).

## Contributing

Ideas and bug reports are welcome in the [issues](https://github.com/MartinZikmund/pkgsweep/issues). You need the [.NET 11 SDK](https://dotnet.microsoft.com/download), and the [Native AOT prerequisites](https://learn.microsoft.com/dotnet/core/deploying/native-aot/#prerequisites) for the last command:

```
dotnet test
dotnet format
dotnet publish src/PkgSweep.Cli -c Release -o publish
```

The [design](docs/design.md#app) explains how to try the app without touching your real caches.

The tests use temporary folders and never touch your real caches.

## Support

If pkgsweep gives you your disk back, you can [sponsor its development](https://github.com/sponsors/MartinZikmund).

## License

[MIT](LICENSE)
