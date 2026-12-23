using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace PkgSweep.Core.NuGet;

/// <summary>Finds NuGet's folders the way NuGet does.</summary>
public sealed partial class NuGetLocations(Func<string, string?> getEnvironmentVariable, string homeFolder, string userConfigFile, string localDataFolder)
{
    public static NuGetLocations ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
        {
            return new(
                Environment.GetEnvironmentVariable,
                home,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NuGet", "NuGet.Config"),
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        }

        // NuGet uses the XDG folder on macOS too, unlike .NET itself.
        var data = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        return new(
            Environment.GetEnvironmentVariable,
            home,
            Path.Combine(home, ".nuget", "NuGet", "NuGet.Config"),
            string.IsNullOrEmpty(data) ? Path.Combine(home, ".local", "share") : data);
    }

    /// <summary>The folder NuGet uses now, followed by the default one if it was left behind.</summary>
    public IReadOnlyList<string> GetGlobalPackagesFolders() => Existing(
        FirstNonEmpty(getEnvironmentVariable("NUGET_PACKAGES"), ReadConfiguredFolder()),
        Path.Combine(homeFolder, ".nuget", "packages"));

    public IReadOnlyList<string> GetHttpCacheFolders() => Existing(
        getEnvironmentVariable("NUGET_HTTP_CACHE_PATH"),
        Path.Combine(localDataFolder, "NuGet", "v3-cache"),
        Path.Combine(localDataFolder, "NuGet", "http-cache"));

    private string? ReadConfiguredFolder()
    {
        try
        {
            var value = XDocument.Load(userConfigFile).Root?.Element("config")?.Elements("add")
                .FirstOrDefault(e => string.Equals((string?)e.Attribute("key"), "globalPackagesFolder", StringComparison.OrdinalIgnoreCase))
                ?.Attribute("value")?.Value;
            return string.IsNullOrWhiteSpace(value)
                ? null
                : Path.GetFullPath(ExpandVariables(value), Path.GetDirectoryName(Path.GetFullPath(userConfigFile))!);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or XmlException)
        {
            return null;
        }
    }

    private string ExpandVariables(string value) =>
        VariablePattern().Replace(value, match => getEnvironmentVariable(match.Groups[1].Value) ?? match.Value);

    [GeneratedRegex("%([^%]+)%")]
    private static partial Regex VariablePattern();

    private static string? FirstNonEmpty(string? first, string? second) => string.IsNullOrWhiteSpace(first) ? second : first;

    private static IReadOnlyList<string> Existing(params string?[] folders) =>
    [
        .. folders
            .Where(f => !string.IsNullOrWhiteSpace(f) && Directory.Exists(f))
            .Select(f => Path.TrimEndingDirectorySeparator(Path.GetFullPath(f!)))
            .DistinctBy(ResolveLink, OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase),
    ];

    private static string ResolveLink(string folder) => Directory.ResolveLinkTarget(folder, returnFinalTarget: true)?.FullName ?? folder;
}
