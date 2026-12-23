using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

namespace PkgSweep.Core.Projects;

/// <summary>Reads which projects were opened recently in Visual Studio, VS Code and Rider.</summary>
public sealed class RecentProjects(string homeFolder, string appDataFolder, string localDataFolder)
{
    private static readonly string[] CodeEditors = ["Code", "Code - Insiders", "VSCodium", "Cursor"];

    /// <returns>Paths of folders, solutions and projects, which may no longer exist.</returns>
    public IReadOnlyList<string> Read() =>
    [
        .. GetFiles(Path.Combine(localDataFolder, "Microsoft", "VisualStudio"), "ApplicationPrivateSettings.xml").SelectMany(ReadVisualStudio),
        .. CodeEditors.SelectMany(name => GetFiles(Path.Combine(appDataFolder, name, "User", "workspaceStorage"), "workspace.json")).SelectMany(ReadCode),
        .. GetFiles(Path.Combine(appDataFolder, "JetBrains"), Path.Combine("options", "recentSolutions.xml")).SelectMany(ReadRider),
    ];

    /// <summary>Finds a file in each subfolder, such as one per installed version.</summary>
    private static IEnumerable<string> GetFiles(string folder, string file) =>
        Directory.Exists(folder) ? Directory.GetDirectories(folder).Select(f => Path.Combine(f, file)).Where(File.Exists) : [];

    private static List<string> ReadVisualStudio(string file) => ReadOrSkip(() =>
    {
        List<string> paths = [];
        var values = XDocument.Load(file).Descendants("collection")
            .Where(c => (string?)c.Attribute("name") == "CodeContainers.Offline")
            .Elements("value")
            .Select(v => v.Value.Trim())
            .Where(v => v.StartsWith('['));
        foreach (var value in values)
        {
            using var json = JsonDocument.Parse(value);
            paths.AddRange(json.RootElement.EnumerateArray().Select(e => e.GetProperty("Value").GetProperty("LocalProperties").GetProperty("FullPath").GetString()).OfType<string>());
        }

        return paths;
    });

    private static List<string> ReadCode(string file) => ReadOrSkip(() =>
    {
        const string Scheme = "file://";
        using var json = JsonDocument.Parse(File.ReadAllBytes(file));
        var found = json.RootElement.TryGetProperty("folder", out var uri) || json.RootElement.TryGetProperty("workspace", out uri);
        if (!found || uri.GetString() is not { } text || !text.StartsWith(Scheme, StringComparison.Ordinal))
        {
            return [];
        }

        // VS Code escapes the colon in file:///d%3A/folder, which the Uri class doesn't treat as a drive.
        var path = Uri.UnescapeDataString(text[Scheme.Length..]);
        return [OperatingSystem.IsWindows() ? path.TrimStart('/') : path];
    });

    private List<string> ReadRider(string file) => ReadOrSkip(() => XDocument.Load(file)
        .Descendants("entry")
        .Select(e => (string?)e.Attribute("key"))
        .OfType<string>()
        .Select(path => path.Replace("$USER_HOME$", homeFolder))
        .ToList());

    /// <summary>These files only help with suggestions, so a damaged one doesn't matter.</summary>
    private static List<string> ReadOrSkip(Func<List<string>> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or XmlException or InvalidOperationException or KeyNotFoundException)
        {
            return [];
        }
    }
}
