using System.Diagnostics;
using System.Globalization;
using PkgSweep.Benchmarks;

// These tools delete from the current user's real caches, and dotnet-nuget-gc can't be pointed anywhere else.
if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
{
    Console.Error.WriteLine("This benchmark deletes NuGet packages, so it only runs on GitHub Actions machines.");
    return 1;
}

if (args is ["limits", var folder])
{
    DiskLimits.Measure(folder);
    return 0;
}

if (args is ["stress", var stressFolder])
{
    DiskLimits.Stress(stressFolder);
    return 0;
}

const int Rounds = 3;
var pkgsweep = Path.GetFullPath(args[0]);
var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

List<Tool> tools =
[
    new("pkgsweep", pkgsweep, ["clean"], ["clean", "--yes"]),
    new("dotnet-nuget-gc", "dotnet-nuget-gc", [], ["--force"]),
];
if (OperatingSystem.IsWindows())
{
    tools.Add(new("NuGetCleaner", "nugetcleaner", ["--days", "30", "--dry-run"], ["--days", "30"]));
}

Console.WriteLine($"{TestCache.PackageCount * TestCache.VersionsPerPackage} versions, {TestCache.PackageCount * TestCache.VersionsPerPackage * TestCache.FilesPerVersion} files, median of {Rounds} runs, {Environment.ProcessorCount} cores");
Console.WriteLine();
Console.WriteLine("| Tool | Preview | Delete | Versions left (expected 500) |");
Console.WriteLine("|---|---|---|---|");
foreach (var tool in tools)
{
    List<TimeSpan> previews = [];
    List<TimeSpan> deletes = [];
    HashSet<int> left = [];
    for (var round = 0; round < Rounds; round++)
    {
        TestCache.Create(root);
        previews.Add(Run(tool.Command, tool.PreviewArguments));
        deletes.Add(Run(tool.Command, tool.DeleteArguments));
        left.Add(TestCache.CountVersions(root));
    }

    Console.WriteLine($"| {tool.Name} | {Median(previews)} | {Median(deletes)} | {string.Join(", ", left)} |");
}

return 0;

static TimeSpan Run(string command, string[] arguments)
{
    ProcessStartInfo start = new(command, arguments) { RedirectStandardOutput = true, RedirectStandardInput = true };
    start.Environment["DOTNET_ROLL_FORWARD"] = "Major";
    var stopwatch = Stopwatch.StartNew();
    using var process = Process.Start(start)!;
    process.StandardInput.Close();
    var output = process.StandardOutput.ReadToEnd();
    process.WaitForExit();
    stopwatch.Stop();
    if (process.ExitCode != 0)
    {
        Console.Error.WriteLine($"{command} exited with code {process.ExitCode}: {output[^Math.Min(output.Length, 500)..]}");
    }

    return stopwatch.Elapsed;
}

static string Median(List<TimeSpan> times) =>
    string.Create(CultureInfo.InvariantCulture, $"{times.Order().ElementAt(times.Count / 2).TotalSeconds:F2} s");

internal sealed record Tool(string Name, string Command, string[] PreviewArguments, string[] DeleteArguments);
