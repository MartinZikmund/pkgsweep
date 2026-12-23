using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;

namespace PkgSweep.Core;

/// <summary>What a cleanup would delete, across all package managers.</summary>
public sealed record CleanupPlan(NuGetPlan NuGet, IReadOnlyList<NpmPlan> Npm)
{
    public long RemovableBytes => NuGet.RemovableBytes + Npm.Sum(n => n.RemovableBytes);

    /// <summary>
    /// Keeps only as much as needed to free the given number of bytes. Downloads go first because losing them costs the least,
    /// then the packages and tools that weren't used for the longest time. Protected packages go last because they may be gone for good.
    /// </summary>
    public CleanupPlan LimitTo(long bytes)
    {
        // Leftovers of an interrupted cleanup are deleted in any case.
        var planned = NuGet.Packages.Sum(p => p.LeftoverBytes) + Npm.Sum(n => n.LeftoverBytes);
        var downloads = Take(NuGet.HttpCaches.SelectMany(c => c.Stale).OrderBy(f => f.LastWrite), f => f.Size);
        var npmFiles = Take(Npm.SelectMany(n => n.Files).OrderBy(f => f.LastWrite), f => f.Size);
        var installed = Take(
            NuGet.Packages.SelectMany(p => p.Removable).Select(p => (Item: (object)p, p.Size, p.Package.LastUsed, p.Package.IsProtected))
                .Concat(Npm.SelectMany(n => n.Tools).Select(t => (Item: (object)t, t.Size, t.LastUsed, IsProtected: false)))
                .OrderBy(i => i.IsProtected).ThenBy(i => i.LastUsed),
            i => i.Size).Select(i => i.Item).ToHashSet();

        return new(
            NuGet with
            {
                Packages = [.. NuGet.Packages.Select(p => p with { Removable = [.. p.Removable.Where(installed.Contains)] })],
                HttpCaches = [.. NuGet.HttpCaches.Select(c => c with { Stale = [.. c.Stale.Where(downloads.Contains)] })],
            },
            [.. Npm.Select(n => n with { Files = [.. n.Files.Where(npmFiles.Contains)], Tools = [.. n.Tools.Where(installed.Contains)] })]);

        HashSet<T> Take<T>(IEnumerable<T> items, Func<T, long> getSize)
        {
            HashSet<T> taken = [];
            foreach (var item in items)
            {
                if (planned >= bytes)
                {
                    break;
                }

                taken.Add(item);
                planned += getSize(item);
            }

            return taken;
        }
    }
}
