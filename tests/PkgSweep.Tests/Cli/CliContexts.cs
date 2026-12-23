using PkgSweep.Cli;

namespace PkgSweep.Tests.Cli;

internal static class CliContexts
{
    /// <summary>Points every cache and setting into a test folder, so nothing touches the real ones.</summary>
    public static CliContext Create(string root, DateTime now, TextWriter output, TextWriter error, bool accessTimesRecorded = true) => new(
        new(_ => null, Path.Combine(root, "home"), Path.Combine(root, "NuGet.Config"), Path.Combine(root, "data")),
        new(_ => null, Path.Combine(root, "home"), Path.Combine(root, ".npmrc"), null, Path.Combine(root, "npm")),
        new(_ => null, Path.Combine(root, "home"), Path.Combine(root, "data")),
        new(Path.Combine(root, "projects.json")),
        Path.Combine(root, "cleanup.lock"),
        new FixedTime(now),
        output,
        error,
        AskUser: null,
        _ => accessTimesRecorded,
        () => [],
        new(() => throw new InvalidOperationException("Tests never touch the real scheduler."), "/tools/pkgsweep", Path.Combine(root, "schedule.json"), Path.Combine(root, "schedule.log"), _ => long.MaxValue));
}
