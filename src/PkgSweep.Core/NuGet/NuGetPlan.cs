namespace PkgSweep.Core.NuGet;

public sealed record RemovablePackage(CachedPackage Package, long Size);

public sealed record PackagesPlan(string Folder, int PackageCount, int ProtectedCount, IReadOnlyList<RemovablePackage> Removable)
{
    public long RemovableBytes => Removable.Sum(p => p.Size);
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
        var removable = FallbackRule.SelectRemovable(packages, now, keepUsedWithin)
            .AsParallel()
            .WithCancellation(cancellationToken)
            .Select(p => new RemovablePackage(p, FolderSize.Measure(p.Path)))
            .OrderByDescending(p => p.Size)
            .ToList();
        return new(folder, packages.Count, packages.Count(p => p.Protection != PackageProtection.None), removable);
    }
}
