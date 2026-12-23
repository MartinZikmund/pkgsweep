using System.Diagnostics;
using System.Globalization;
using PkgSweep.Core;
using PkgSweep.Core.NuGet;

namespace PkgSweep.Benchmarks;

/// <summary>Compares how many deletions to run at once, and whether the drive still accepts writes meanwhile.</summary>
internal static class DiskLimits
{
    private const int Packages = 150;

    public static void Measure(string folder)
    {
        var root = Path.Combine(folder, "packages");
        Console.WriteLine($"{Packages * 9} of {Packages * 10} versions deleted, {Packages * 9 * TestCache.FilesPerVersion} files, {Environment.ProcessorCount} cores");
        Console.WriteLine();
        Console.WriteLine("| At once | Delete | Slowest write meanwhile | Most threads | Versions left (expected 150) |");
        Console.WriteLine("|---|---|---|---|---|");
        foreach (var limit in (int[])[1, 2, 4, 8, 16, 32, -1])
        {
            TestCache.Create(root, Packages);
            var removable = FallbackRule.SelectRemovable(GlobalPackagesFolder.Scan(root), DateTimeOffset.UtcNow, TimeSpan.FromDays(30));
            using CancellationTokenSource stop = new();
            var slowestWrite = TimeSpan.Zero;
            var mostThreads = 0;
            Thread watcher = new(() =>
            {
                var probe = Path.Combine(folder, "probe.txt");
                while (!stop.IsCancellationRequested)
                {
                    var write = Stopwatch.StartNew();
                    File.WriteAllText(probe, "probe");
                    File.Delete(probe);
                    slowestWrite = write.Elapsed > slowestWrite ? write.Elapsed : slowestWrite;
                    mostThreads = Math.Max(mostThreads, ThreadPool.ThreadCount);
                    Thread.Sleep(20);
                }
            });
            watcher.Start();

            DiskWork.MaxParallel = limit;
            var delete = Stopwatch.StartNew();
            PackageRemover.Remove(root, removable);
            delete.Stop();
            stop.Cancel();
            watcher.Join();
            DiskWork.MaxParallel = 8;

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {(limit < 0 ? "no limit" : limit)} | {delete.Elapsed.TotalSeconds:F1} s | {slowestWrite.TotalMilliseconds:F0} ms | {mostThreads} | {TestCache.CountVersions(root)} |"));
        }
    }
}
