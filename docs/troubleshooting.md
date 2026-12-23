# Troubleshooting

## pkgsweep removed a package I need

Restore again with `dotnet restore` or `npm install`, which downloads it. To prevent it, make sure the project is inside one of your roots (`pkgsweep roots list`), and use a higher `--days` if you work on it rarely.

## "this drive doesn't record access times"

ReFS, Dev Drives, macOS and some Linux setups don't record when a file was last read. pkgsweep still works there, but it can only see when a package was installed. Adding your roots matters more on such drives. [More about this](how-it-decides.md#when-was-something-last-used)

## "Searching for projects" takes long

Searching a million folders takes up to a minute. Choose roots that hold your projects, not a whole drive. On drives that don't record access times, the search runs before every cleanup, unless the last one is less than 10 minutes old.

## Packages were skipped

They were in use, or were used after pkgsweep made its plan. Close your IDE and stop running builds, then run `pkgsweep clean` again.

## "packages are out of the cache but not fully deleted"

The cleanup was interrupted, a file was in use, or the drive was too slow. The packages are in a `.pkgsweep-trash` folder inside the cache, and the next `pkgsweep clean` deletes them. You can also delete that folder yourself.

## The drive became very slow during a cleanup

This happened once, with an early version on a nearly full ReFS drive: other programs couldn't write to it for 19 minutes, then it recovered by itself. Since then, pkgsweep runs at most eight disk operations at once and pauses when the drive responds slowly. We couldn't reproduce it, so the exact cause isn't known.

If it happens to you, wait for the drive to recover, and please [open an issue](https://github.com/MartinZikmund/pkgsweep/issues) with your Windows version, file system and free space. To be careful, clean in small steps with `--free 5GB`, while no builds are running.

## "Another cleanup is running"

Only one cleanup can delete at a time. Wait for the other one to finish. The lock disappears with its process, even if it crashed.

## "The project list is damaged"

pkgsweep deletes nothing in that case. Delete the file named in the message and add your folders again with `pkgsweep roots add`.
