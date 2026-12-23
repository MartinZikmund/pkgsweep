namespace PkgSweep.Core;

/// <param name="Skipped">Items it couldn't delete, because they're in use or the drive was too slow.</param>
public sealed record CacheResult(string Folder, long FreedBytes, int Skipped);

/// <summary>What a cleanup did, across all package managers.</summary>
public sealed record CleanupResult(IReadOnlyList<RemovalResult> Packages, IReadOnlyList<CacheResult> HttpCaches, IReadOnlyList<CacheResult> Npm)
{
    public long FreedBytes => Packages.Sum(p => p.FreedBytes) + HttpCaches.Sum(c => c.FreedBytes) + Npm.Sum(n => n.FreedBytes);

    public int SkippedItems => Packages.Sum(p => p.Skipped.Count + p.LeftInTrash) + HttpCaches.Sum(c => c.Skipped) + Npm.Sum(n => n.Skipped);
}
