using System.Text.RegularExpressions;

namespace PkgSweep.Core.Npm;

/// <summary>Finds npm's cache the way npm does.</summary>
/// <param name="defaultPrefix">Where npm installs global packages and keeps its global npmrc, unless configured otherwise.</param>
public sealed partial class NpmLocations(Func<string, string?> getEnvironmentVariable, string homeFolder, string userConfigFile, string? defaultPrefix, string defaultFolder)
{
    public static NpmLocations ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var userConfig = Path.Combine(home, ".npmrc");
        return OperatingSystem.IsWindows()
            ? new(
                Environment.GetEnvironmentVariable,
                home,
                userConfig,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "npm-cache"))
            : new(
                Environment.GetEnvironmentVariable,
                home,
                userConfig,
                FindNodePrefix(Environment.GetEnvironmentVariable("PATH")),
                Path.Combine(home, ".npm"));
    }

    /// <summary>The folder npm uses now, followed by the default one if it was left behind.</summary>
    public IReadOnlyList<string> GetCacheFolders() =>
    [
        .. new[] { ReadConfiguredFolder(), defaultFolder }
            .OfType<string>()
            .Where(folder => Directory.Exists(Path.Combine(folder, "_cacache")))
            .Select(FilePaths.Normalize)
            .Distinct(FilePaths.Comparer),
    ];

    private string? ReadConfiguredFolder()
    {
        var prefix = FromEnvironment("prefix") ?? ReadSetting(userConfigFile, "prefix") ?? defaultPrefix;
        var value = FromEnvironment("cache")
            ?? ReadSetting(userConfigFile, "cache")
            ?? (prefix is null ? null : ReadSetting(Path.Combine(prefix, "etc", "npmrc"), "cache"));
        var path = value?.StartsWith("~/", StringComparison.Ordinal) == true ? Path.Combine(homeFolder, value[2..]) : value;
        return Path.IsPathFullyQualified(path ?? "") ? path : null;
    }

    private string? FromEnvironment(string setting) =>
        new[] { $"npm_config_{setting}", $"NPM_CONFIG_{setting.ToUpperInvariant()}" }.Select(getEnvironmentVariable).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    private string? ReadSetting(string file, string name)
    {
        try
        {
            var value = File.Exists(file)
                ? File.ReadLines(file).Select(line => Setting().Match(line)).LastOrDefault(match => match.Success && match.Groups[1].Value == name)?.Groups[2].Value
                : null;
            return string.IsNullOrWhiteSpace(value) ? null : Variable().Replace(value, match => getEnvironmentVariable(match.Groups[1].Value) ?? match.Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Outside Windows, the prefix is the folder that holds node's bin folder.</summary>
    private static string? FindNodePrefix(string? path) => (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
        .Where(folder => File.Exists(Path.Combine(folder, "node")))
        .Select(folder => Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)))
        .FirstOrDefault();

    [GeneratedRegex("""^\s*(\w+)\s*=\s*["']?(.*?)["']?\s*$""")]
    private static partial Regex Setting();

    [GeneratedRegex(@"\$\{([^}]+)\}")]
    private static partial Regex Variable();
}
