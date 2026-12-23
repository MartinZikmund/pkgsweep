using PkgSweep.Core.Projects;

namespace PkgSweep.Core.NuGet;

public sealed record RemovablePackage(CachedPackage Package, long Size, RemovalReason Reason);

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
public sealed record NuGetPlan(IReadOnlyList<PackagesPlan> Packages, IReadOnlyList<HttpCachePlan> HttpCaches, bool KnowsProjects)
{
    public long RemovableBytes => Packages.Sum(p => p.RemovableBytes) + HttpCaches.Sum(c => c.RemovableBytes);

    public static NuGetPlan Create(NuGetLocations locations, IReadOnlyCollection<ProjectInfo> projects, DateTimeOffset now, TimeSpan activeWithin, CancellationToken cancellationToken = default) => new(
        [.. locations.GetGlobalPackagesFolders().Select(folder => PlanPackages(folder, projects, now, activeWithin, cancellationToken))],
        [.. locations.GetHttpCacheFolders().Select(folder => new HttpCachePlan(folder, HttpCacheFolder.FindStale(folder, now, cancellationToken)))],
        projects.Count > 0 && projects.All(p => p.IsReadable || now - p.LastActive > activeWithin));

    private static PackagesPlan PlanPackages(string folder, IReadOnlyCollection<ProjectInfo> projects, DateTimeOffset now, TimeSpan activeWithin, CancellationToken cancellationToken)
    {
        var packages = GlobalPackagesFolder.Scan(folder, cancellationToken);
        var selected = ProjectRule.SelectRemovable(packages, projects, now, activeWithin);
        var stats = new FolderStats[selected.Count];
        DiskWork.ForEach(Enumerable.Range(0, selected.Count), i => stats[i] = FolderStats.Measure(selected[i].Package.Path), cancellationToken);

        // A build without a restore reads a package's libraries but not its metadata, so check every file.
        var removable = selected.Zip(stats)
            .Where(p => now - p.Second.LastAccess > (p.First.Reason == RemovalReason.NotNeeded ? ProjectRule.KeepUsedWithin : activeWithin))
            .Select(p => new RemovablePackage(p.First.Package with { LastUsed = Max(p.First.Package.LastUsed, p.Second.LastAccess) }, p.Second.Size, p.First.Reason))
            .OrderByDescending(p => p.Size)
            .ToList();
        var trash = Path.Combine(folder, PackageRemover.TrashFolderName);
        var leftover = Directory.Exists(trash) ? FolderStats.MeasureSizeInParallel(trash, cancellationToken) : 0;
        return new(folder, packages.Count, packages.Count(p => p.Protection != PackageProtection.None), removable, leftover);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
