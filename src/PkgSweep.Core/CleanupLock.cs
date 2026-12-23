namespace PkgSweep.Core;

/// <summary>Held while deleting, so only one cleanup runs at a time.</summary>
public static class CleanupLock
{
    /// <summary>Returns null when another cleanup holds the lock.</summary>
    public static IDisposable? TryTake(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        try
        {
            return new FileStream(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
