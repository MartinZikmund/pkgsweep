using System.Collections.Concurrent;
using PkgSweep.Core.NuGet;

namespace PkgSweep.Core;

public enum SkipReason
{
    InUse,
    UsedSinceScan,
}

public sealed record SkippedPackage(CachedPackage Package, SkipReason Reason);

/// <param name="LeftInTrash">Packages that are out of the cache but still have to be deleted by the next run.</param>
public sealed record RemovalResult(int Removed, long FreedBytes, IReadOnlyList<SkippedPackage> Skipped, int LeftInTrash = 0);

public static class PackageRemover
{
    public const string TrashFolderName = ".pkgsweep-trash";

    /// <summary>
    /// Moves each package into a trash folder first, so NuGet never sees half a package, then deletes the trash.
    /// </summary>
    public static RemovalResult Remove(string root, IEnumerable<CachedPackage> packages, CancellationToken cancellationToken = default) =>
        Remove(root, packages, DriveGuard.For(root), cancellationToken);

    internal static RemovalResult Remove(string root, IEnumerable<CachedPackage> packages, DriveGuard guard, CancellationToken cancellationToken = default)
    {

        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var items = packages.ToList();
        if (items.Find(p => !IsVersionFolderIn(root, p.Path)) is { } outsider)
        {
            throw new ArgumentException($"'{outsider.Path}' is not a package in '{root}'.", nameof(packages));
        }

        var trash = Directory.CreateDirectory(Path.Combine(root, TrashFolderName));
        ConcurrentBag<SkippedPackage> skipped = [];
        DiskWork.ForEach(items, package =>
        {
            if (!cancellationToken.IsCancellationRequested && TryMoveToTrash(package, trash.FullName) is { } reason)
            {
                skipped.Add(new(package, reason));
            }
        });

        var moved = trash.GetDirectories();
        var freed = 0L;
        DiskWork.ForEach(moved, folder =>
        {
            if (guard.WaitUntilResponsive())
            {
                Interlocked.Add(ref freed, FolderDeleter.Delete(folder));
            }
        });
        var left = trash.GetDirectories().Length;
        DeleteIfEmpty(trash.FullName);

        cancellationToken.ThrowIfCancellationRequested();
        return new(items.Count - skipped.Count, freed, [.. skipped], left);
    }

    private static SkipReason? TryMoveToTrash(CachedPackage package, string trash)
    {
        try
        {
            if (GlobalPackagesFolder.GetLastUsed(new(package.Path)) > package.LastUsed || FolderStats.Measure(package.Path).LastAccess > package.LastUsed)
            {
                return SkipReason.UsedSinceScan;
            }

            // Windows refuses this while any file in the folder is open.
            Directory.Move(package.Path, Path.Combine(trash, Guid.NewGuid().ToString("N")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SkipReason.InUse;
        }

        DeleteIfEmpty(Path.GetDirectoryName(package.Path)!);
        return null;
    }

    private static bool IsVersionFolderIn(string root, string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(path))), root, StringComparison.OrdinalIgnoreCase);

    private static void DeleteIfEmpty(string folder)
    {
        try
        {
            Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not empty, or already gone.
        }
    }
}
