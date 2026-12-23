namespace PkgSweep.Core;

public static class FileRemover
{
    /// <summary>Deletes files that didn't change since the scan. Returns the freed bytes and how many files it couldn't delete.</summary>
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
                if (File.GetLastWriteTimeUtc(file.Path) == file.LastWrite.UtcDateTime)
                {
                    File.Delete(file.Path);
                    Interlocked.Add(ref freed, file.Size);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                Interlocked.Increment(ref failed);
            }
        });
        return (freed, failed);
    }
}
