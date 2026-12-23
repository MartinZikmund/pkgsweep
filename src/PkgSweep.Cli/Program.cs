using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

var dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pkgsweep");
var canAsk = !Console.IsInputRedirected && !Console.IsOutputRedirected;
return CliApp.Run(args, new(
    NuGetLocations.ForCurrentUser(),
    NpmLocations.ForCurrentUser(),
    OtherCaches.ForCurrentUser(),
    new(Path.Combine(dataFolder, "projects.json")),
    Path.Combine(dataFolder, "cleanup.lock"),
    TimeProvider.System,
    Console.Out,
    Console.Error,
    canAsk ? Console.ReadLine : null,
    AccessTimes.AreRecorded,
    RootSuggestions.ForCurrentUser));
