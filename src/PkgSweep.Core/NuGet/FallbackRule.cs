namespace PkgSweep.Core.NuGet;

/// <summary>Decides what can go when no project is known to use a package.</summary>
public static class FallbackRule
{
    public static IReadOnlyList<CachedPackage> SelectRemovable(IEnumerable<CachedPackage> packages, DateTimeOffset now, TimeSpan keepUsedWithin, bool includeProtected = false)
    {
        List<CachedPackage> removable = [];
        foreach (var versions in packages.GroupBy(p => p.Id, StringComparer.OrdinalIgnoreCase))
        {
            var latest = versions.Max(p => p.Version);
            var latestStable = versions.Where(p => !p.Version.IsPrerelease).Max(p => p.Version);

            removable.AddRange(versions.Where(p =>
                p.Version != latest
                && p.Version != latestStable
                && (includeProtected || !p.IsProtected)
                && now - p.LastUsed > keepUsedWithin));
        }

        return removable;
    }
}
