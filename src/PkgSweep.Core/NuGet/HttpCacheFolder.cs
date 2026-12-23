namespace PkgSweep.Core.NuGet;

public sealed record CachedFile(string Path, long Size);

public static class HttpCacheFolder
{
    /// <summary>NuGet only reuses cached responses for 30 minutes by default. A day leaves plenty of room.</summary>
    public static readonly TimeSpan KeepFor = TimeSpan.FromHours(24);

    private static readonly EnumerationOptions Options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint,
    };

    public static IReadOnlyList<CachedFile> FindStale(string root, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(root))
        {
            return [];
        }

        var cutoff = (now - KeepFor).UtcDateTime;
        List<CachedFile> stale = [];
        foreach (var file in new DirectoryInfo(root).EnumerateFiles("*", Options))
        {
            cancellationToken.ThrowIfCancellationRequested();

            // NuGet leaves .dat-new files behind when a download is interrupted.
            if (file.Extension is ".dat" or ".dat-new" && file.LastWriteTimeUtc < cutoff)
            {
                stale.Add(new(file.FullName, file.Length));
            }
        }

        return stale;
    }

    /// <summary>Deletes what it can and returns the freed bytes and the number of files it couldn't delete.</summary>
    public static (long FreedBytes, int Failed) Remove(string root, IEnumerable<CachedFile> files)
    {
        var guard = DriveGuard.For(root);
        var freed = 0L;
        var failed = 0;
        DiskWork.ForEach(files, file =>
        {
            if (!guard.WaitUntilResponsive())
            {
                Interlocked.Increment(ref failed);
                return;
            }

            try
            {
                File.Delete(file.Path);
                Interlocked.Add(ref freed, file.Size);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Interlocked.Increment(ref failed);
            }
        });
        return (freed, failed);
    }
}
