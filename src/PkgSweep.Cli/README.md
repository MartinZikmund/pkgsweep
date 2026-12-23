# pkgsweep

Cleans your NuGet and npm caches **without deleting the packages your projects still need**. One small native executable for Windows, macOS and Linux, on x64 and Arm64.

```
dotnet tool install -g pkgsweep

pkgsweep roots add ~/dev   # say where your projects are, at any depth
pkgsweep status            # how big is each cache, and how much can go?
pkgsweep clean             # show what would be deleted, then ask
```

- **Nothing is deleted without your "yes"**, typed in the terminal or given with `--yes`.
- **Packages your active projects need stay**, and so do packages that may not be downloadable again.
- **Ready for scripts and AI agents:** add `--json` to any command.
- **Can run in the background:** `pkgsweep schedule weekly --when-free-below 50GB`

[Documentation](https://github.com/MartinZikmund/pkgsweep#documentation) · [How pkgsweep decides](https://github.com/MartinZikmund/pkgsweep/blob/main/docs/how-it-decides.md) · [Report a problem](https://github.com/MartinZikmund/pkgsweep/issues)
