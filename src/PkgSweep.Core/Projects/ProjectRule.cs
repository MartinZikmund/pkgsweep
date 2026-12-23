using PkgSweep.Core.NuGet;

namespace PkgSweep.Core.Projects;

public enum RemovalReason
{
    /// <summary>Projects use this package, but no active one needs this version.</summary>
    NotNeeded,

    /// <summary>The fallback rule removes it.</summary>
    OldVersion,
}

public sealed record SelectedPackage(CachedPackage Package, RemovalReason Reason);

/// <summary>Decides what can go based on the packages that active projects need.</summary>
public static class ProjectRule
{
    /// <summary>Protects packages of projects that pkgsweep hasn't found yet.</summary>
    public static readonly TimeSpan KeepUsedWithin = TimeSpan.FromDays(7);

    public static IReadOnlyList<SelectedPackage> SelectRemovable(IEnumerable<CachedPackage> packages, IReadOnlyCollection<ProjectInfo> projects, DateTimeOffset now, TimeSpan activeWithin, bool includeProtected = false)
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
            .. byKnown[true].Where(p => (includeProtected || !p.IsProtected) && now - p.LastUsed > KeepUsedWithin && !IsNeeded(p)).Select(p => new SelectedPackage(p, RemovalReason.NotNeeded)),
            .. FallbackRule.SelectRemovable(byKnown[false], now, activeWithin, includeProtected).Where(p => !IsNeeded(p)).Select(p => new SelectedPackage(p, RemovalReason.OldVersion)),
        ];

        bool IsNeeded(CachedPackage package) => needed.Contains(new(package.Id, package.Version.ToNormalizedString()));
    }
}
