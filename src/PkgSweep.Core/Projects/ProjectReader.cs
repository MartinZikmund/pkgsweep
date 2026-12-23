using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using NuGet.Versioning;

namespace PkgSweep.Core.Projects;

public static class ProjectReader
{
    public const string CacheFileName = "project.nuget.cache";

    private static readonly JsonDocumentOptions JsonOptions = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };
    private static readonly EnumerationOptions BuildOutput = new() { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true };

    /// <summary>Reads which packages a project needs from the files NuGet writes during a restore.</summary>
    public static ProjectInfo Read(string objFolder)
    {
        HashSet<PackageKey> packages = [];
        var lastActive = DateTimeOffset.MinValue;
        try
        {
            lastActive = GetNewestWrite(objFolder);
            var projectFile = ReadCache(Path.Combine(objFolder, CacheFileName), packages);
            if (File.Exists(projectFile))
            {
                lastActive = Max(lastActive, File.GetLastWriteTimeUtc(projectFile));
                ReadSdksFromProject(projectFile, packages);
            }

            foreach (var folder in GetParents(objFolder).Union(GetParents(projectFile)))
            {
                ReadPins(folder, packages);
            }

            return new(objFolder, lastActive, packages);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or XmlException or InvalidOperationException or KeyNotFoundException)
        {
            return new(objFolder, lastActive, packages, IsReadable: false);
        }
    }

    private static DateTimeOffset GetNewestWrite(string objFolder) =>
        new DirectoryInfo(objFolder).EnumerateFiles("*", BuildOutput).Aggregate(DateTimeOffset.MinValue, (newest, file) => Max(newest, file.LastWriteTimeUtc));

    /// <returns>The path of the project file, or null when it isn't a full path.</returns>
    private static string? ReadCache(string file, HashSet<PackageKey> packages)
    {
        using var json = ReadJson(file);
        foreach (var expected in json.RootElement.GetProperty("expectedPackageFiles").EnumerateArray())
        {
            // <packages folder>/<id>/<version>/<file>
            if (expected.GetString()?.Split('/', '\\') is [.., var id, var version, _])
            {
                packages.Add(new(id, version));
            }
        }

        return json.RootElement.TryGetProperty("projectFilePath", out var path) && Path.IsPathFullyQualified(path.GetString() ?? "") ? path.GetString() : null;
    }

    private static void ReadPins(string folder, HashSet<PackageKey> packages)
    {
        var globalJson = Path.Combine(folder, "global.json");
        if (File.Exists(globalJson))
        {
            using var json = ReadJson(globalJson);
            if (json.RootElement.TryGetProperty("msbuild-sdks", out var sdks))
            {
                foreach (var sdk in sdks.EnumerateObject())
                {
                    Add(packages, sdk.Name, sdk.Value.GetString());
                }
            }
        }

        foreach (var manifest in (string[])[Path.Combine(folder, ".config", "dotnet-tools.json"), Path.Combine(folder, "dotnet-tools.json")])
        {
            if (File.Exists(manifest))
            {
                using var json = ReadJson(manifest);
                if (json.RootElement.TryGetProperty("tools", out var tools))
                {
                    foreach (var tool in tools.EnumerateObject())
                    {
                        Add(packages, tool.Name, tool.Value.GetProperty("version").GetString());
                    }
                }
            }
        }

        foreach (var shared in (string[])[Path.Combine(folder, "Directory.Build.props"), Path.Combine(folder, "Directory.Build.targets")])
        {
            if (File.Exists(shared))
            {
                ReadSdksFromProject(shared, packages);
            }
        }
    }

    private static void ReadSdksFromProject(string file, HashSet<PackageKey> packages)
    {
        foreach (var element in XDocument.Load(file).Descendants())
        {
            var version = element.Attribute("Version")?.Value;
            switch (element.Name.LocalName)
            {
                case "Project":
                    foreach (var sdk in (element.Attribute("Sdk")?.Value ?? "").Split(';'))
                    {
                        if (sdk.Split('/') is [var id, var pinned])
                        {
                            Add(packages, id.Trim(), pinned);
                        }
                    }

                    break;
                case "Sdk" when element.Attribute("Name") is { } name:
                    Add(packages, name.Value, version);
                    break;
                case "Import" when element.Attribute("Sdk") is { } sdk:
                    Add(packages, sdk.Value, version);
                    break;
            }
        }
    }

    private static void Add(HashSet<PackageKey> packages, string id, string? version)
    {
        if (NuGetVersion.TryParse(version, out var parsed))
        {
            packages.Add(new(id, parsed.ToNormalizedString()));
        }
    }

    private static IEnumerable<string> GetParents(string? path)
    {
        for (var folder = Path.GetDirectoryName(path); !string.IsNullOrEmpty(folder); folder = Path.GetDirectoryName(folder))
        {
            yield return folder;
        }
    }

    // Reading from a stream skips a byte order mark.
    private static JsonDocument ReadJson(string file)
    {
        using var stream = File.OpenRead(file);
        return JsonDocument.Parse(stream, JsonOptions);
    }

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
