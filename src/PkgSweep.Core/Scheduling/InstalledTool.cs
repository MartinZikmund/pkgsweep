namespace PkgSweep.Core.Scheduling;

public static class InstalledTool
{
    private const string Command = "pkgsweep";

    /// <summary>Returns a path to the running pkgsweep that stays the same after an update.</summary>
    /// <param name="executable">The running program.</param>
    /// <param name="packagesFolders">NuGet's package folders, which dnx runs tools from.</param>
    public static string GetStablePath(string executable, IEnumerable<string> packagesFolders)
    {
        if (packagesFolders.Any(folder => FilePaths.IsInside(executable, folder)))
        {
            throw new IOException("This pkgsweep runs from the NuGet cache and could disappear from there. Run 'dotnet tool install -g pkgsweep' first, then schedule it with the installed one.");
        }

        // A .NET tool runs from <tools>/.store/pkgsweep/<version>/..., and <tools> has a command that starts the latest one.
        var store = $"{Path.DirectorySeparatorChar}.store{Path.DirectorySeparatorChar}";
        var index = executable.LastIndexOf(store, StringComparison.Ordinal);
        if (index < 0)
        {
            return executable;
        }

        string[] names = [Command, $"{Command}.exe", $"{Command}.cmd"];
        return names.Select(name => Path.Combine(executable[..index], name)).FirstOrDefault(File.Exists) ?? executable;
    }
}
