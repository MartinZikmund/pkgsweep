using System.Text.RegularExpressions;

namespace PkgSweep.Core.Npm;

/// <summary>Finds npm's cache the way npm does.</summary>
/// <param name="configFiles">The npmrc files, most important first.</param>
public sealed partial class NpmLocations(Func<string, string?> getEnvironmentVariable, string homeFolder, IReadOnlyList<string> configFiles, string defaultFolder)
{
    public static NpmLocations ForCurrentUser()
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var userConfig = Path.Combine(home, ".npmrc");
        return OperatingSystem.IsWindows()
            ? new(
                Environment.GetEnvironmentVariable,
                home,
                [userConfig, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "npm", "etc", "npmrc")],
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "npm-cache"))
            : new(
                Environment.GetEnvironmentVariable,
                home,
                [userConfig, "/usr/local/etc/npmrc", "/opt/homebrew/etc/npmrc", "/usr/etc/npmrc"],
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
        var value = new[] { getEnvironmentVariable("npm_config_cache"), getEnvironmentVariable("NPM_CONFIG_CACHE") }
            .Concat(configFiles.Select(ReadConfigFile))
            .FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        var path = value?.StartsWith("~/", StringComparison.Ordinal) == true ? Path.Combine(homeFolder, value[2..]) : value;
        return Path.IsPathFullyQualified(path ?? "") ? path : null;
    }

    private string? ReadConfigFile(string file)
    {
        try
        {
            var value = File.Exists(file)
                ? File.ReadLines(file).Select(line => CacheSetting().Match(line)).LastOrDefault(match => match.Success)?.Groups[1].Value
                : null;
            return value is null ? null : Variable().Replace(value, match => getEnvironmentVariable(match.Groups[1].Value) ?? match.Value);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    [GeneratedRegex("""^\s*cache\s*=\s*["']?(.*?)["']?\s*$""")]
    private static partial Regex CacheSetting();

    [GeneratedRegex(@"\$\{([^}]+)\}")]
    private static partial Regex Variable();
}
