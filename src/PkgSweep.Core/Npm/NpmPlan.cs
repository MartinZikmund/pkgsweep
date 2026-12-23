namespace PkgSweep.Core.Npm;

/// <summary>A tool that npx installed to run it.</summary>
public sealed record NpmTool(string Path, long Size, DateTimeOffset LastUsed);

/// <summary>What a cleanup of one npm cache would delete. Creating a plan never changes the cache.</summary>
/// <param name="IsKnownFormat">False when npm uses a cache format pkgsweep doesn't know, so it leaves the downloads alone.</param>
/// <param name="Files">Old downloads, and files npm no longer lists.</param>
/// <param name="UncheckedTools">Tools that stay because the drive doesn't record when they were used.</param>
/// <param name="LeftoverBytes">What an interrupted cleanup left in the trash folder.</param>
public sealed record NpmPlan(string Folder, bool IsKnownFormat, IReadOnlyList<CachedFile> Files, IReadOnlyList<NpmTool> Tools, int UncheckedTools, long LeftoverBytes)
{
    public long RemovableBytes => Files.Sum(f => f.Size) + Tools.Sum(t => t.Size) + LeftoverBytes;

    public static NpmPlan Create(string folder, DateTimeOffset now, TimeSpan keepFor, bool accessTimesRecorded, CancellationToken cancellationToken = default)
    {
        var files = NpmCacheIndex.FindRemovable(Path.Combine(folder, "_cacache"), now, keepFor, cancellationToken);
        var tools = GetTools(Path.Combine(folder, "_npx"));
        return new(
            folder,
            files is not null,
            files ?? [],
            accessTimesRecorded ? [.. tools.Select(Measure).Where(t => now - t.LastUsed > keepFor).OrderByDescending(t => t.Size)] : [],
            accessTimesRecorded ? 0 : tools.Count,
            Trash.MeasureLeftover(folder, cancellationToken));
    }

    /// <summary>Deletes what's in the plan and returns the freed bytes and the number of items it had to skip.</summary>
    public (long FreedBytes, int Skipped) Remove()
    {
        var (freedFiles, skipped) = FileRemover.Remove(Folder, Files);
        Trash trash = new(Folder, DriveGuard.For(Folder));
        foreach (var tool in Tools)
        {
            try
            {
                if (Measure(tool.Path).LastUsed > tool.LastUsed)
                {
                    skipped++;
                    continue;
                }

                trash.Add(tool.Path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                skipped++;
            }
        }

        var (freedTools, left) = trash.Empty();
        return (freedFiles + freedTools, skipped + left);
    }

    private static List<string> GetTools(string folder) => Directory.Exists(folder)
        ? [.. Directory.EnumerateDirectories(folder, "*", new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint }).Where(tool => File.Exists(Path.Combine(tool, "package.json")))]
        : [];

    private static NpmTool Measure(string tool)
    {
        var stats = FolderStats.Measure(tool);
        return new(tool, stats.Size, stats.LastAccess);
    }
}
