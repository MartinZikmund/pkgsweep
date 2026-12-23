using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.Core;

/// <param name="ActiveWithin">How recently a project or package must have been used to count as used. 30 days by default.</param>
/// <param name="IncludeProtected">Also plans packages that may not be downloadable again.</param>
public sealed record PlanOptions(bool NuGet = true, bool Npm = true, TimeSpan? ActiveWithin = null, bool IncludeProtected = false);

/// <summary>Works out what can go. The command line and the app both use this, so they follow the same rules.</summary>
public sealed class CleanupPlanner(NuGetLocations nuget, NpmLocations npm, ProjectStore store, TimeProvider time, Func<string, bool> areAccessTimesRecorded)
{
    public static readonly TimeSpan DefaultActiveWithin = TimeSpan.FromDays(30);

    public static readonly TimeSpan SearchInterval = TimeSpan.FromDays(7);

    /// <summary>Long enough to look at a preview and then delete without searching twice.</summary>
    public static readonly TimeSpan SearchIntervalWithoutAccessTimes = TimeSpan.FromMinutes(10);

    /// <summary>
    /// How old the last search for projects may be before something is deleted.
    /// Without access times, only a fresh search protects the packages of new projects.
    /// </summary>
    public TimeSpan SearchIntervalBeforeCleanup =>
        nuget.GetGlobalPackagesFolders().All(areAccessTimesRecorded) ? SearchInterval : SearchIntervalWithoutAccessTimes;

    /// <summary>Rechecks the known projects, and searches for new ones if the last search is too long ago.</summary>
    /// <param name="onSearch">Called before a search, because that can take a minute.</param>
    public ProjectUpdate UpdateProjects(TimeSpan searchAfter, Action? onSearch = null, CancellationToken cancellationToken = default)
    {
        var list = store.Load();
        var now = time.GetUtcNow();
        if (ProjectCatalog.NeedsSearch(list, now, searchAfter))
        {
            onSearch?.Invoke();
        }

        var update = ProjectCatalog.Update(list, now, searchAfter, cancellationToken);
        if (list.Roots.Count > 0)
        {
            store.Save(update.List);
        }

        return update;
    }

    public CleanupPlan Create(IReadOnlyList<ProjectInfo> projects, PlanOptions options, CancellationToken cancellationToken = default)
    {
        var now = time.GetUtcNow();
        var activeWithin = options.ActiveWithin ?? DefaultActiveWithin;
        return new(
            options.NuGet ? NuGetPlan.Create(nuget, projects, now, activeWithin, options.IncludeProtected, cancellationToken) : new([], [], KnowsProjects: false),
            options.Npm ? [.. npm.GetCacheFolders().Select(f => NpmPlan.Create(f, now, activeWithin, areAccessTimesRecorded(f), cancellationToken))] : []);
    }
}
