using System.Collections.Concurrent;

namespace PkgSweep.Core.Projects;

/// <param name="UnavailableRoots">Roots that don't exist right now, such as an unplugged drive.</param>
public sealed record ProjectSearchResult(IReadOnlyList<string> ObjFolders, IReadOnlyList<string> UnavailableRoots);

/// <summary>Finds the folders where NuGet writes its restore output.</summary>
public static class ProjectFinder
{
    private static readonly HashSet<string> Skipped = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", "bin", "node_modules", "TestResults", "$RECYCLE.BIN", "System Volume Information",
    };

    private static readonly EnumerationOptions WithoutLinks = new() { AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true };

    public static ProjectSearchResult Find(IEnumerable<string> roots, CancellationToken cancellationToken = default)
    {
        var comparer = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        var all = roots.Select(root => Path.TrimEndingDirectorySeparator(Path.GetFullPath(root))).ToHashSet(comparer);
        var available = all.Where(Directory.Exists).ToList();
        ConcurrentBag<string> found = [];

        for (IReadOnlyCollection<string> level = available; level.Count > 0;)
        {
            ConcurrentBag<string> next = [];
            DiskWork.ForEach(
                level,
                folder =>
                {
                    foreach (var child in GetFolders(folder))
                    {
                        var name = Path.GetFileName(child);
                        if (name.Equals("obj", StringComparison.OrdinalIgnoreCase))
                        {
                            AddProjects(child, found);
                        }
                        else if (!Skipped.Contains(name) && !all.Contains(child))
                        {
                            // A root inside another root is searched on its own.
                            next.Add(child);
                        }
                    }
                },
                cancellationToken);
            level = next;
        }

        return new([.. found.Order(comparer)], [.. all.Except(available, comparer)]);
    }

    private static void AddProjects(string obj, ConcurrentBag<string> found)
    {
        if (HasRestoreOutput(obj))
        {
            found.Add(obj);
            return;
        }

        // With an artifacts folder, every project has its own folder inside a shared obj.
        foreach (var project in GetFolders(obj).Where(HasRestoreOutput))
        {
            found.Add(project);
        }
    }

    private static bool HasRestoreOutput(string folder) => File.Exists(Path.Combine(folder, ProjectReader.CacheFileName));

    private static string[] GetFolders(string folder)
    {
        try
        {
            return Directory.GetDirectories(folder, "*", WithoutLinks);
        }
        catch (IOException)
        {
            // Deleted or disconnected during the search.
            return [];
        }
    }
}
