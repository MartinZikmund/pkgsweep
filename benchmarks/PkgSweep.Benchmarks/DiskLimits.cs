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

    /// <summary>Forces hundreds of threads and keeps other writers busy, like a cleanup during a few large builds.</summary>
    public static void Stress(string folder)
    {
        const int StressPackages = 300;
        const int Writers = 12;
        var root = Path.Combine(folder, "packages");
        Console.WriteLine($"{StressPackages * 9} versions, {StressPackages * 9 * TestCache.FilesPerVersion} files of 96 KB, {Writers} other writers, {Environment.ProcessorCount} cores");
        Console.WriteLine();
        Console.WriteLine("| At once | Delete | Slowest write meanwhile | Writes over 1 s | Most threads | Versions left (expected 300) |");
        Console.WriteLine("|---|---|---|---|---|---|");
        foreach (var limit in (int[])[8, 640, 8, 640])
        {
            TestCache.Create(root, StressPackages, 96 * 1024);
            var removable = FallbackRule.SelectRemovable(GlobalPackagesFolder.Scan(root), DateTimeOffset.UtcNow, TimeSpan.FromDays(30));
            using CancellationTokenSource stop = new();
            var slowest = new TimeSpan[Writers];
            var slow = 0;
            var writers = Enumerable.Range(0, Writers).Select(i => new Thread(() =>
            {
                var own = Directory.CreateDirectory(Path.Combine(folder, $"build{i}")).FullName;
                var content = new byte[64 * 1024];
                for (var n = 0; !stop.IsCancellationRequested; n++)
                {
                    var write = Stopwatch.StartNew();
                    var file = Path.Combine(own, $"{n % 200}.obj");
                    File.WriteAllBytes(file, content);
                    if (n % 3 == 0)
                    {
                        File.Delete(file);
                    }

                    slowest[i] = write.Elapsed > slowest[i] ? write.Elapsed : slowest[i];
                    if (write.Elapsed > TimeSpan.FromSeconds(1))
                    {
                        Interlocked.Increment(ref slow);
                    }
                }
            })).ToList();
            writers.ForEach(w => w.Start());

            ThreadPool.SetMinThreads(Math.Max(limit, Environment.ProcessorCount), Environment.ProcessorCount);
            DiskWork.MaxParallel = limit;
            var mostThreads = 0;
            using Timer count = new(_ => mostThreads = Math.Max(mostThreads, Process.GetCurrentProcess().Threads.Count), null, 0, 100);
            var delete = Stopwatch.StartNew();
            PackageRemover.Remove(root, removable);
            delete.Stop();
            stop.Cancel();
            writers.ForEach(w => w.Join());
            DiskWork.MaxParallel = 8;

            Console.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"| {limit} | {delete.Elapsed.TotalSeconds:F1} s | {slowest.Max().TotalMilliseconds:F0} ms | {slow} | {mostThreads} | {TestCache.CountVersions(root)} |"));
        }
    }
}
