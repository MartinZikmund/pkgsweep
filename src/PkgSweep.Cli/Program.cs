using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

var canAsk = !Console.IsInputRedirected && !Console.IsOutputRedirected;
return CliApp.Run(args, new(
    NuGetLocations.ForCurrentUser(),
    NpmLocations.ForCurrentUser(),
    OtherCaches.ForCurrentUser(),
    new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pkgsweep", "projects.json")),
    TimeProvider.System,
    Console.Out,
    Console.Error,
    canAsk ? Console.ReadLine : null,
    AccessTimes.AreRecorded,
    RootSuggestions.ForCurrentUser));
