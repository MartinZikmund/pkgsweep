using System.IO.Enumeration;

namespace PkgSweep.Core;

public static class FolderSize
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static long Measure(string folder) =>
        new FileSystemEnumerable<long>(folder, (ref entry) => entry.Length, Options)
        {
            ShouldIncludePredicate = (ref entry) => !entry.IsDirectory,
        }.Sum();

    /// <summary>Measures a cache with many subfolders, several at a time.</summary>
    public static long MeasureInParallel(string folder, CancellationToken cancellationToken = default)
    {
        DirectoryInfo root = new(folder);
        var total = root.EnumerateFiles().Sum(f => f.Length);
        ParallelOptions options = new() { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Environment.ProcessorCount };
        EnumerationOptions skipLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint };
        Parallel.ForEach(root.EnumerateDirectories("*", skipLinks), options, child => Interlocked.Add(ref total, Measure(child.FullName)));
        return total;
    }
}
