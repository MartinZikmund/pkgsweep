# How pkgsweep decides

## NuGet packages

A package version goes when **all** of these are true:

- No active project needs it.
- It wasn't used in the last 7 days.
- It can be downloaded again.

### Which projects are active?

A project is active if its project file, restore output or build output changed in the last 30 days. You can change that with `--days`.

### What does a project need?

- Every package and version in `obj/project.nuget.cache`, which NuGet writes with each restore. That includes indirect dependencies and packages the SDK downloads itself.
- The MSBuild SDKs and .NET tools pinned in `global.json`, `dotnet-tools.json`, `Directory.Build.props`, `Directory.Build.targets` or the project file.

### What if no project mentions a package?

Some packages are used without any project listing them. For these, and for everything if you haven't added any roots, pkgsweep keeps:

- the latest stable version,
- the latest preview, if it's newer,
- everything used in the last 30 days (`--days`).

The same applies to the whole cache while pkgsweep can't read an active project, because that project might need anything.

### Which packages can't be downloaded again?

NuGet records where each package came from. Packages from a local folder, or without a known source, stay. `status` shows how many there are.

If you're sure you don't need old versions of those either, `pkgsweep clean --include-protected` treats them like all others. Look at the preview first, because they may be gone for good.

## NuGet downloads

NuGet keeps raw downloads in its HTTP cache and reuses them for 30 minutes by default. pkgsweep removes everything older than a day.

## npm

- **Downloads:** entries older than 30 days go (`--days`), together with files that no remaining entry uses. npm records when it stored a file, not when it last used it, so the worst case is one extra download.
- **`npx` tools:** go when they weren't used in the last 30 days (`--days`).
- **Unknown format:** if npm starts to use a cache format pkgsweep doesn't know, it leaves the downloads alone and says so.

## When was something last used?

pkgsweep checks when any file of a package was last read. Some drives don't record that, for example ReFS (including Dev Drives), macOS and some Linux setups. pkgsweep tests each drive and tells you. On such drives:

- "Used" means "installed".
- pkgsweep searches for new projects before every cleanup, unless the last search is less than 10 minutes old.
- `npx` tools always stay, because pkgsweep can't tell which ones are in use.

## How does it find projects?

It searches your [roots](commands.md#pkgsweep-roots) and remembers what it finds. Known projects are checked on every run. The search for new ones runs again when the last one is more than 7 days old.

It doesn't look into `.git`, `.vs`, `bin`, `node_modules` or `TestResults`, and doesn't follow links. If a root isn't available, such as an unplugged drive, pkgsweep uses what it last knew about the projects there.

## How does it delete?

1. It checks again that a package wasn't used in the meantime.
2. It moves the package into a `.pkgsweep-trash` folder on the same drive. That's a single step, so NuGet never sees half a package. On Windows, this fails if a file is open, and the package is skipped.
3. It deletes the trash, with at most eight operations at once.

Downloads are single files, so they're deleted directly.

While deleting, pkgsweep keeps timing a tiny test write. If that takes more than a second, it pauses. After about a minute of pauses, it stops, and the next cleanup finishes the job.
