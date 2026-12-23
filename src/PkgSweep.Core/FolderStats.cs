using System.IO.Enumeration;

namespace PkgSweep.Core;

/// <param name="LastAccess">When any file in the folder was last read, as far as the drive records it.</param>
public readonly record struct FolderStats(long Size, DateTimeOffset LastAccess)
{
    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static FolderStats Measure(string folder)
    {
        FileSystemEnumerable<FolderStats> files = new(folder, (ref entry) => new(entry.Length, entry.LastAccessTimeUtc), Options)
        {
            ShouldIncludePredicate = (ref entry) => !entry.IsDirectory,
        };

        var size = 0L;
        var lastAccess = DateTimeOffset.MinValue;
        foreach (var file in files)
        {
            size += file.Size;
            lastAccess = file.LastAccess > lastAccess ? file.LastAccess : lastAccess;
        }

        return new(size, lastAccess);
    }

    /// <summary>Measures a cache with many subfolders, several at a time.</summary>
    public static long MeasureSizeInParallel(string folder, CancellationToken cancellationToken = default)
    {
        DirectoryInfo root = new(folder);
        var total = root.EnumerateFiles().Sum(f => f.Length);
        ParallelOptions options = new() { CancellationToken = cancellationToken, MaxDegreeOfParallelism = Environment.ProcessorCount };
        EnumerationOptions skipLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint };
        Parallel.ForEach(root.EnumerateDirectories("*", skipLinks), options, child => Interlocked.Add(ref total, Measure(child.FullName).Size));
        return total;
    }
}
