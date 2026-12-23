using PkgSweep.Cli;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;
using PkgSweep.Core.Scheduling;

var canShowLogo = args.Length == 0 && !Console.IsOutputRedirected && Console.WindowWidth > Logo.Width;
var canAsk = !Console.IsInputRedirected && !Console.IsOutputRedirected;
return CliApp.Run(args, new(
    NuGetLocations.ForCurrentUser(),
    NpmLocations.ForCurrentUser(),
    OtherCaches.ForCurrentUser(),
    new(UserFiles.Projects),
    UserFiles.CleanupLock,
    TimeProvider.System,
    Console.Out,
    Console.Error,
    canAsk ? Console.ReadLine : null,
    AccessTimes.AreRecorded,
    RootSuggestions.ForCurrentUser,
    new(
        Schedulers.ForCurrentUser,
        Environment.ProcessPath!,
        Path.Combine(UserFiles.Folder, "schedule.json"),
        Path.Combine(UserFiles.Folder, "schedule.log"),
        folder => new DriveInfo(folder).AvailableFreeSpace),
    canShowLogo ? SetColor : null));

static void SetColor(ConsoleColor? color)
{
    // See https://no-color.org
    if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR")))
    {
        return;
    }

    if (color is { } value)
    {
        Console.ForegroundColor = value;
    }
    else
    {
        Console.ResetColor();
    }
}
