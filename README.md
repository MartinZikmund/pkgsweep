<img src="assets/logo.svg" width="128" alt="pkgsweep logo: a broom sweeping up a package">

# pkgsweep

A fast, cross-platform command-line tool that cleans package caches without deleting the packages you still use.

> [!NOTE]
> pkgsweep is in the design stage. There is nothing to install yet, and everything below describes the plan for v1.

## Why

Package caches grow forever. Most cleanup tools either wipe the whole cache or delete by age, which also removes packages your current projects need. pkgsweep checks what your projects reference first.

## Planned for v1

- **NuGet and npm cleanup**, including NuGet's HTTP cache.
- **Project-aware rules for NuGet:** a package version goes only when no project active in the last 30 days references it. If pkgsweep doesn't know where your projects are, it keeps the latest stable version, any newer preview, and everything used in the last 30 days.
- **Safe by default:** `clean` only shows a preview until you confirm. Packages that can't be downloaded again are kept.
- **Size report for other caches**, such as Gradle, Cargo, uv, pnpm, Maven and Go.
- **Made for scripts and AI agents:** JSON output, clear exit codes and no prompts when run unattended.
- **Runs on its own if you want it to:** one opt-in command sets up a regular cleanup with your system's own scheduler.
- **One small native executable** for Windows, macOS and Linux, on x64 and Arm64, built with C# and Native AOT.

```
pkgsweep roots add ~/dev           # say where your projects are
pkgsweep status                    # how big each cache is and how much can go
pkgsweep clean                     # preview what would be deleted, and why
pkgsweep clean --yes               # delete it
pkgsweep clean --free 20GB --yes   # stop once 20 GB has been freed
pkgsweep status --json             # for scripts and AI agents
pkgsweep schedule weekly           # clean up automatically
```

AI agents can use the [pkgsweep skill](skills/pkgsweep/SKILL.md), which explains when to run it and how to read the result.

The full plan is in the [v1 design](docs/design.md). Ideas for later versions are in the [issues](https://github.com/MartinZikmund/pkgsweep/issues).

## Support

If pkgsweep gives you your disk back, you can [sponsor its development](https://github.com/sponsors/MartinZikmund).

## License

[MIT](LICENSE)
