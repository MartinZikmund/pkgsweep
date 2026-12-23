namespace PkgSweep.Core.NuGet;

public sealed record RemovablePackage(CachedPackage Package, long Size);

/// <param name="LeftoverBytes">What an interrupted cleanup left in the trash folder.</param>
public sealed record PackagesPlan(string Folder, int PackageCount, int ProtectedCount, IReadOnlyList<RemovablePackage> Removable, long LeftoverBytes)
{
    public long RemovableBytes => Removable.Sum(p => p.Size) + LeftoverBytes;
}

public sealed record HttpCachePlan(string Folder, IReadOnlyList<CachedFile> Stale)
{
    public long RemovableBytes => Stale.Sum(f => f.Size);
}

/// <summary>What a cleanup would delete. Creating a plan never changes the cache.</summary>
public sealed record NuGetPlan(IReadOnlyList<PackagesPlan> Packages, IReadOnlyList<HttpCachePlan> HttpCaches)
{
    public long RemovableBytes => Packages.Sum(p => p.RemovableBytes) + HttpCaches.Sum(c => c.RemovableBytes);

    public static NuGetPlan Create(NuGetLocations locations, DateTimeOffset now, TimeSpan keepUsedWithin, CancellationToken cancellationToken = default) => new(
        [.. locations.GetGlobalPackagesFolders().Select(folder => PlanPackages(folder, now, keepUsedWithin, cancellationToken))],
        [.. locations.GetHttpCacheFolders().Select(folder => new HttpCachePlan(folder, HttpCacheFolder.FindStale(folder, now, cancellationToken)))]);

    private static PackagesPlan PlanPackages(string folder, DateTimeOffset now, TimeSpan keepUsedWithin, CancellationToken cancellationToken)
    {
        var packages = GlobalPackagesFolder.Scan(folder, cancellationToken);
        var selected = FallbackRule.SelectRemovable(packages, now, keepUsedWithin);
        var stats = new FolderStats[selected.Count];
        DiskWork.ForEach(Enumerable.Range(0, selected.Count), i => stats[i] = FolderStats.Measure(selected[i].Path), cancellationToken);

        // A build without a restore reads a package's libraries but not its metadata, so check every file.
        var removable = selected.Zip(stats)
            .Where(p => now - p.Second.LastAccess > keepUsedWithin)
            .Select(p => new RemovablePackage(p.First with { LastUsed = Max(p.First.LastUsed, p.Second.LastAccess) }, p.Second.Size))
            .OrderByDescending(p => p.Size)
            .ToList();
        var trash = Path.Combine(folder, PackageRemover.TrashFolderName);
        var leftover = Directory.Exists(trash) ? FolderStats.MeasureSizeInParallel(trash, cancellationToken) : 0;
        return new(folder, packages.Count, packages.Count(p => p.Protection != PackageProtection.None), removable, leftover);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
