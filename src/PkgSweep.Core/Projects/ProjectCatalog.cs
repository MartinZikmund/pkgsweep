namespace PkgSweep.Core.Projects;

/// <param name="UnavailableRoots">Roots that don't exist right now. Their projects are the ones from the last time they did.</param>
public sealed record ProjectUpdate(ProjectList List, IReadOnlyList<string> UnavailableRoots, bool Searched);

/// <summary>Keeps the list of projects up to date without searching every root each time.</summary>
public static class ProjectCatalog
{
    public static bool NeedsSearch(ProjectList list, DateTimeOffset now, TimeSpan searchAfter) =>
        list.Roots.Count > 0 && (list.LastSearch is not { } last || now - last >= searchAfter);

    public static ProjectUpdate Update(ProjectList list, DateTimeOffset now, TimeSpan searchAfter, CancellationToken cancellationToken = default)
    {
        var unavailable = list.Roots.Where(root => !Directory.Exists(root)).ToList();
        var search = NeedsSearch(list, now, searchAfter);

        var lastKnown = list.Projects.ToLookup(p => unavailable.Any(root => FilePaths.IsInside(p.ObjFolder, root)));
        IReadOnlyList<string> folders = search
            ? ProjectFinder.Find(list.Roots, cancellationToken).ObjFolders
            : [.. lastKnown[false].Select(p => p.ObjFolder).Where(ProjectFinder.HasRestoreOutput)];

        var projects = new ProjectInfo[folders.Count];
        DiskWork.ForEach(Enumerable.Range(0, projects.Length), i => projects[i] = ProjectReader.Read(folders[i]), cancellationToken);
        return new(
            list with { LastSearch = search ? now : list.LastSearch, Projects = [.. projects, .. lastKnown[true]] },
            unavailable,
            search);
    }
}
