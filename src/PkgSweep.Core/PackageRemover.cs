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
    /// <summary>
    /// Moves each package into a trash folder before deleting it, so NuGet never sees half a package.
    /// </summary>
    /// <param name="onFreed">Called from several threads with the size of each deleted package.</param>
    /// <param name="cancellationToken">Stops the cleanup early. Packages it didn't reach stay in the cache.</param>
    public static RemovalResult Remove(string root, IEnumerable<CachedPackage> packages, Action<long>? onFreed = null, CancellationToken cancellationToken = default) =>
        Remove(root, packages, DriveGuard.For(root), onFreed, cancellationToken);

    internal static RemovalResult Remove(string root, IEnumerable<CachedPackage> packages, DriveGuard guard, Action<long>? onFreed = null, CancellationToken cancellationToken = default)
    {
        root = FilePaths.Normalize(root);
        var items = packages.ToList();
        if (items.Find(p => !IsVersionFolderIn(root, p.Path)) is { } outsider)
        {
            throw new ArgumentException($"'{outsider.Path}' is not a package in '{root}'.", nameof(packages));
        }

        Trash trash = new(root, guard);
        ConcurrentBag<SkippedPackage> skipped = [];
        var removed = 0;
        var freed = 0L;
        DiskWork.ForEach(items, package =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            if (TryMoveToTrash(package, trash, out var trashed) is { } reason)
            {
                skipped.Add(new(package, reason));
                return;
            }

            Interlocked.Increment(ref removed);
            var bytes = trash.Delete(trashed!);
            Interlocked.Add(ref freed, bytes);
            onFreed?.Invoke(bytes);
        });

        // Finishes what this or an earlier run couldn't delete.
        var (leftover, left) = trash.Empty(onFreed, cancellationToken);
        return new(removed, freed + leftover, [.. skipped], left);
    }

    private static SkipReason? TryMoveToTrash(CachedPackage package, Trash trash, out DirectoryInfo? trashed)
    {
        trashed = null;
        try
        {
            if (GlobalPackagesFolder.GetLastUsed(new(package.Path)) > package.LastUsed || FolderStats.Measure(package.Path).LastAccess > package.LastUsed)
            {
                return SkipReason.UsedSinceScan;
            }

            trashed = trash.Add(package.Path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SkipReason.InUse;
        }

        FolderDeleter.DeleteIfEmpty(Path.GetDirectoryName(package.Path)!);
        return null;
    }

    private static bool IsVersionFolderIn(string root, string path) =>
        string.Equals(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(path))), root, StringComparison.OrdinalIgnoreCase);
}
