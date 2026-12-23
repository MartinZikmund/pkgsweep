namespace PkgSweep.Core;

/// <summary>Files that the command line and the app share, so both know the same projects and never clean at the same time.</summary>
public static class UserFiles
{
    public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "pkgsweep");

    public static string Projects => Path.Combine(Folder, "projects.json");

    public static string CleanupLock => Path.Combine(Folder, "cleanup.lock");
}
