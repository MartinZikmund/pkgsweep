namespace PkgSweep.Core;

public static class AccessTimes
{
    /// <summary>Checks whether the drive updates access times, which ReFS and some Linux mounts don't.</summary>
    public static bool AreRecorded(string folder)
    {
        var probe = Path.Combine(folder, $".pkgsweep-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(probe, "probe");
            var old = DateTime.UtcNow.AddDays(-7);
            File.SetLastAccessTimeUtc(probe, old);
            File.ReadAllText(probe);
            return File.GetLastAccessTimeUtc(probe) - old > TimeSpan.FromDays(1);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            File.Delete(probe);
        }
    }
}
