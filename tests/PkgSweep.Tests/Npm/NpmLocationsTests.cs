using PkgSweep.Core.Npm;

namespace PkgSweep.Tests.Npm;

[TestClass]
public sealed class NpmLocationsTests
{
    private readonly TempFolder _root = new();
    private readonly Dictionary<string, string> _environment = [];

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    [DataRow("npm_config_cache")]
    [DataRow("NPM_CONFIG_CACHE")]
    public void EnvironmentVariableBeatsConfig_AndTheOldDefaultFolderIsStillFound(string variable)
    {
        var leftBehind = Cache("default");
        Config($"cache={Cache("from-config")}");
        _environment[variable] = Cache("from-environment");

        CollectionAssert.AreEqual(new[] { _environment[variable], leftBehind }, Find());
    }

    [TestMethod]
    [DataRow("cache={0}")]
    [DataRow("; comment\nprefix=/x\n  cache = \"{0}\"")]
    [DataRow("cache=${{ROOT}}/configured")]
    [DataRow("cache=~/../configured")]
    public void ReadsTheConfigFile(string config)
    {
        var expected = Cache("configured");
        Directory.CreateDirectory(Path.Combine(_root.Path, "home"));
        _environment["ROOT"] = _root.Path;
        Config(string.Format(System.Globalization.CultureInfo.InvariantCulture, config, expected));

        CollectionAssert.AreEqual(new[] { expected }, Find());
    }

    [TestMethod]
    [DataRow("npm_config_prefix", "")]
    [DataRow("", "prefix={0}")]
    public void ReadsTheGlobalConfigFromAMovedPrefix(string variable, string userConfig)
    {
        var expected = Cache("configured");
        var prefix = Path.Combine(_root.Path, "moved prefix");
        Directory.CreateDirectory(Path.Combine(prefix, "etc"));
        File.WriteAllText(Path.Combine(prefix, "etc", "npmrc"), $"cache={expected}");
        _environment[variable] = prefix;
        Config(string.Format(System.Globalization.CultureInfo.InvariantCulture, userConfig, prefix));

        CollectionAssert.AreEqual(new[] { expected }, Find());
    }

    [TestMethod]
    public void ReadsTheGlobalConfigFromTheDefaultPrefix()
    {
        var expected = Cache("configured");
        Directory.CreateDirectory(Path.Combine(_root.Path, "prefix", "etc"));
        File.WriteAllText(Path.Combine(_root.Path, "prefix", "etc", "npmrc"), $"cache={expected}");

        CollectionAssert.AreEqual(new[] { expected }, Find());
    }

    [TestMethod]
    public void IgnoresFoldersThatAreNotAnNpmCache()
    {
        _environment["npm_config_cache"] = Directory.CreateDirectory(Path.Combine(_root.Path, "photos")).FullName;

        Assert.IsEmpty(Find());
    }

    private string[] Find() =>
        [.. new NpmLocations(_environment.GetValueOrDefault, Path.Combine(_root.Path, "home"), ConfigFile, Path.Combine(_root.Path, "prefix"), Path.Combine(_root.Path, "default")).GetCacheFolders()];

    private string ConfigFile => Path.Combine(_root.Path, ".npmrc");

    private void Config(string content) => File.WriteAllText(ConfigFile, content);

    private string Cache(string name)
    {
        var folder = Path.Combine(_root.Path, name);
        Directory.CreateDirectory(Path.Combine(folder, "_cacache"));
        return folder;
    }
}
