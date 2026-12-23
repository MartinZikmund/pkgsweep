using PkgSweep.Core.NuGet;

namespace PkgSweep.Core.Projects;

/// <summary>Decides what can go based on the packages that active projects need.</summary>
public static class ProjectRule
{
    /// <summary>Protects packages of projects that pkgsweep hasn't found yet.</summary>
    public static readonly TimeSpan KeepUsedWithin = TimeSpan.FromDays(7);

    public static IReadOnlyList<CachedPackage> SelectRemovable(IEnumerable<CachedPackage> packages, IReadOnlyCollection<ProjectInfo> projects, DateTimeOffset now, TimeSpan activeWithin)
    {
        var active = projects.Where(p => now - p.LastActive <= activeWithin).ToList();
        var needed = active.SelectMany(p => p.Packages).ToHashSet();

        // An active project that can't be read might need anything, so then no package counts as known.
        var known = active.All(p => p.IsReadable)
            ? projects.SelectMany(p => p.Packages).Select(p => p.Id).ToHashSet()
            : [];

        var byKnown = packages.ToLookup(p => known.Contains(p.Id.ToLowerInvariant()));
        return
        [
            .. byKnown[true].Where(p => p.Protection == PackageProtection.None && now - p.LastUsed > KeepUsedWithin && !IsNeeded(p)),
            .. FallbackRule.SelectRemovable(byKnown[false], now, activeWithin).Where(p => !IsNeeded(p)),
        ];

        bool IsNeeded(CachedPackage package) => needed.Contains(new(package.Id, package.Version.ToNormalizedString()));
    }
}
