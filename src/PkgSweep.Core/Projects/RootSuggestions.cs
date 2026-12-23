namespace PkgSweep.Core.Projects;

/// <summary>Suggests which folders to search for projects.</summary>
public static class RootSuggestions
{
    public static IReadOnlyList<string> ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var localData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Suggest(
            new RecentProjects(home, appData, localData).Read(),
            [home, .. DriveInfo.GetDrives().Select(d => d.Name)],
            [Path.GetTempPath(), appData, localData]);
    }

    /// <summary>Combines projects into the topmost folders that aren't too broad to search.</summary>
    /// <param name="tooBroad">Folders like drives and the home folder. Folders that contain these are too broad as well.</param>
    /// <param name="temporary">Projects in these folders are ignored.</param>
    public static IReadOnlyList<string> Suggest(IEnumerable<string> recentPaths, IEnumerable<string> tooBroad, IEnumerable<string> temporary)
    {
        List<string> broad = [.. tooBroad.Select(FilePaths.Normalize)];
        List<string> ignored = [.. temporary.Select(FilePaths.Normalize)];

        var projects = recentPaths.Select(GetFolder).OfType<string>().ToHashSet(FilePaths.Comparer);
        projects.UnionWith(projects.SelectMany(GetWorktrees).ToList());
        return
        [
            .. projects
                .Where(p => !ignored.Any(i => FilePaths.Comparer.Equals(p, i) || FilePaths.IsInside(p, i)))
                .Select(GetTopFolder)
                .OfType<string>()
                .GroupBy(p => p, FilePaths.Comparer)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, FilePaths.Comparer)
                .Select(g => g.Key),
        ];

        string? GetTopFolder(string project)
        {
            string? top = null;
            for (var folder = project; folder is not null && Path.GetDirectoryName(folder) is not null; folder = Path.GetDirectoryName(folder))
            {
                if (broad.Any(b => FilePaths.Comparer.Equals(b, folder) || FilePaths.IsInside(b, folder)))
                {
                    break;
                }

                top = folder;
            }

            return top;
        }
    }

    private static string? GetFolder(string path)
    {
        // Checking a network path that isn't reachable can take very long.
        if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return null;
        }

        return Directory.Exists(path) ? FilePaths.Normalize(path)
            : File.Exists(path) ? Path.GetDirectoryName(FilePaths.Normalize(path))
            : null;
    }

    private static IEnumerable<string> GetWorktrees(string project)
    {
        for (var folder = project; folder is not null; folder = Path.GetDirectoryName(folder))
        {
            if (!Path.Exists(Path.Combine(folder, ".git")))
            {
                continue;
            }

            var worktrees = Path.Combine(folder, ".git", "worktrees");
            return Directory.Exists(worktrees)
                ? Directory.GetDirectories(worktrees)
                    .Select(w => Path.Combine(w, "gitdir"))
                    .Where(File.Exists)
                    .Select(f => Path.GetDirectoryName(File.ReadAllText(f).Trim()))
                    .OfType<string>()
                    .Select(GetFolder)
                    .OfType<string>()
                : [];
        }

        return [];
    }
}
