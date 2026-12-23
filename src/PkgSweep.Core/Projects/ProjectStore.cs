using System.Text.Json;
using System.Text.Json.Serialization;

namespace PkgSweep.Core.Projects;

/// <param name="Roots">Folders to search for projects.</param>
/// <param name="LastSearch">When all roots were last searched, or null when they have to be searched again.</param>
public sealed record ProjectList(IReadOnlyList<string> Roots, DateTimeOffset? LastSearch, IReadOnlyList<ProjectInfo> Projects)
{
    /// <summary>The next update searches the new root.</summary>
    public ProjectList AddRoot(string folder)
    {
        var root = FilePaths.Normalize(folder);
        return Roots.Contains(root, FilePaths.Comparer) ? this : this with { Roots = [.. Roots, root], LastSearch = null };
    }

    /// <summary>Whether a search already includes this folder.</summary>
    public bool Covers(string folder)
    {
        var path = FilePaths.Normalize(folder);
        return Roots.Any(root => FilePaths.Comparer.Equals(root, path) || FilePaths.IsInside(path, root));
    }

    public IEnumerable<ProjectInfo> GetProjectsIn(string root) => Projects.Where(p => FilePaths.IsInside(p.ObjFolder, root));

    /// <summary>Returns null when the folder isn't a root.</summary>
    public ProjectList? RemoveRoot(string folder)
    {
        var root = FilePaths.Normalize(folder);
        if (!Roots.Contains(root, FilePaths.Comparer))
        {
            return null;
        }

        List<string> roots = [.. Roots.Where(r => !FilePaths.Comparer.Equals(r, root))];
        return this with { Roots = roots, Projects = [.. Projects.Where(p => roots.Any(r => FilePaths.IsInside(p.ObjFolder, r)))] };
    }
}

/// <summary>Remembers the roots and their projects between runs.</summary>
public sealed class ProjectStore(string file)
{
    private const int CurrentVersion = 1;

    public ProjectList Load()
    {
        if (!File.Exists(file))
        {
            return new([], null, []);
        }

        try
        {
            using var stream = File.OpenRead(file);
            var saved = JsonSerializer.Deserialize(stream, ProjectStoreJson.Default.SavedList);
            if (saved is not { Version: CurrentVersion })
            {
                throw new InvalidDataException($"The project list {file} is empty or was written by a newer pkgsweep.");
            }

            var packages = saved.Packages.Select(p => p.Split('/')).Select(p => new PackageKey(p[0], p[1])).ToList();
            return new(
                saved.Roots,
                saved.LastSearch,
                [.. saved.Projects.Select(p => new ProjectInfo(p.Obj, p.LastActive, p.Packages.Select(i => packages[i]).ToHashSet(), p.IsReadable))]);
        }
        catch (Exception e) when (e is JsonException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            throw new InvalidDataException($"The project list {file} is damaged. Delete it and add your folders again with 'pkgsweep roots add'.", e);
        }
    }

    public void Save(ProjectList list)
    {
        // Projects share most packages, so each package is written once.
        Dictionary<PackageKey, int> indexes = [];
        List<string> packages = [];
        List<SavedProject> projects = [];
        foreach (var project in list.Projects)
        {
            projects.Add(new(project.ObjFolder, project.LastActive, project.IsReadable, [.. project.Packages.Select(GetIndex)]));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        using (var stream = File.Create(temporary))
        {
            JsonSerializer.Serialize(stream, new(CurrentVersion, list.Roots, list.LastSearch, packages, projects), ProjectStoreJson.Default.SavedList);
        }

        File.Move(temporary, file, overwrite: true);

        int GetIndex(PackageKey package)
        {
            if (!indexes.TryGetValue(package, out var index))
            {
                index = indexes[package] = packages.Count;
                packages.Add($"{package.Id}/{package.Version}");
            }

            return index;
        }
    }
}

internal sealed record SavedList(int Version, IReadOnlyList<string> Roots, DateTimeOffset? LastSearch, IReadOnlyList<string> Packages, IReadOnlyList<SavedProject> Projects);

internal sealed record SavedProject(string Obj, DateTimeOffset LastActive, bool IsReadable, IReadOnlyList<int> Packages);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SavedList))]
internal sealed partial class ProjectStoreJson : JsonSerializerContext;
