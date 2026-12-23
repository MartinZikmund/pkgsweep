using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Core.NuGet;

var canAsk = !Console.IsInputRedirected && !Console.IsOutputRedirected;
return CliApp.Run(args, new(
    NuGetLocations.ForCurrentUser(),
    TimeProvider.System,
    Console.Out,
    Console.Error,
    canAsk ? Console.ReadLine : null,
    AccessTimes.AreRecorded));
