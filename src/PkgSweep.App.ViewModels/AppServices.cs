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
}
