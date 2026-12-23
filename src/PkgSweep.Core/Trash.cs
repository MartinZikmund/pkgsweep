namespace PkgSweep.Core;

/// <summary>Takes folders out of a cache in one step, so package managers never see half a folder, then deletes them.</summary>
internal sealed class Trash(string root, DriveGuard guard)
{
    public const string FolderName = ".pkgsweep-trash";

    private readonly DirectoryInfo _folder = Directory.CreateDirectory(Path.Combine(root, FolderName));

    /// <summary>Measures what an interrupted cleanup left behind.</summary>
    public static long MeasureLeftover(string root, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(root, FolderName);
        return Directory.Exists(folder) ? FolderStats.MeasureSizeInParallel(folder, cancellationToken) : 0;
    }

    /// <summary>Windows refuses this while any file in the folder is open.</summary>
    public DirectoryInfo Add(string folder)
    {
        var target = Path.Combine(_folder.FullName, Guid.NewGuid().ToString("N"));
        Directory.Move(folder, target);
        return new(target);
    }

    /// <summary>Returns the freed bytes, or 0 when the drive is too slow. Whatever is left stays for the next run.</summary>
    public long Delete(DirectoryInfo folder) => guard.WaitUntilResponsive() ? FolderDeleter.Delete(folder) : 0;

    /// <summary>Returns the freed bytes and how many folders are left for the next run.</summary>
    public (long FreedBytes, int Left) Empty(Action<long>? onFreed = null, CancellationToken cancellationToken = default)
    {
        var freed = 0L;
        DiskWork.ForEach(_folder.GetDirectories(), folder =>
        {
            if (!cancellationToken.IsCancellationRequested && Delete(folder) is > 0 and var bytes)
            {
                Interlocked.Add(ref freed, bytes);
                onFreed?.Invoke(bytes);
            }
        });
        var left = _folder.GetDirectories().Length;
        FolderDeleter.DeleteIfEmpty(_folder.FullName);
        return (freed, left);
    }
}
