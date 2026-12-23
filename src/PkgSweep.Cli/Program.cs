using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;
using PkgSweep.Core.Scheduling;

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
    RootSuggestions.ForCurrentUser,
    new(
        Schedulers.ForCurrentUser,
        Environment.ProcessPath!,
        Path.Combine(dataFolder, "schedule.json"),
        Path.Combine(dataFolder, "schedule.log"),
        folder => new DriveInfo(folder).AvailableFreeSpace)));
