using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.App.ViewModels;

/// <summary>Everything the app needs from the outside world.</summary>
/// <param name="LockFile">Held while deleting, so only one cleanup runs at a time.</param>
/// <param name="SuggestRoots">Finds folders that probably hold the user's projects.</param>
public sealed record AppServices(
    CleanupPlanner Planner,
    OtherCaches Others,
    ProjectStore Projects,
    string LockFile,
    TimeProvider Time,
    Func<string, bool> AreAccessTimesRecorded,
    Func<IReadOnlyList<string>> SuggestRoots)
{
    public static AppServices ForCurrentUser()
    {
        ProjectStore projects = new(UserFiles.Projects);
        return new(
            new(NuGetLocations.ForCurrentUser(), NpmLocations.ForCurrentUser(), projects, TimeProvider.System, AccessTimes.AreRecorded),
            OtherCaches.ForCurrentUser(),
            projects,
            UserFiles.CleanupLock,
            TimeProvider.System,
            AccessTimes.AreRecorded,
            RootSuggestions.ForCurrentUser);
    }

    /// <summary>Keeps all caches and settings in one folder, to try the app without touching the real ones.</summary>
    public static AppServices ForFolder(string folder, TimeProvider time, Func<string, bool> areAccessTimesRecorded, Func<IReadOnlyList<string>> suggestRoots)
    {
        var home = Path.Combine(folder, "home");
        var data = Path.Combine(folder, "data");
        ProjectStore projects = new(Path.Combine(folder, "projects.json"));
        return new(
            new(
                new(_ => null, home, Path.Combine(folder, "NuGet.Config"), data),
                new(_ => null, home, Path.Combine(folder, ".npmrc"), null, Path.Combine(folder, "npm")),
                projects,
                time,
                areAccessTimesRecorded),
            new(_ => null, home, data),
            projects,
            Path.Combine(folder, "cleanup.lock"),
            time,
            areAccessTimesRecorded,
            suggestRoots);
    }
}
