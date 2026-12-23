using PkgSweep.Core.NuGet;

namespace PkgSweep.Tests.NuGet;

[TestClass]
public sealed class NuGetLocationsTests
{
    private readonly TempFolder _root = new();
    private readonly Dictionary<string, string> _environment = [];

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void GlobalPackages_DefaultsToTheHomeFolder()
    {
        var expected = Folder("home", ".nuget", "packages");

        CollectionAssert.AreEqual(new[] { expected }, Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void GlobalPackages_EnvironmentVariableBeatsConfig_AndTheOldDefaultFolderIsStillFound()
    {
        var leftBehind = Folder("home", ".nuget", "packages");
        Config(Folder("from-config"));
        _environment["NUGET_PACKAGES"] = Folder("from-environment");

        CollectionAssert.AreEqual(
            new[] { _environment["NUGET_PACKAGES"], leftBehind },
            Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void GlobalPackages_ReadsTheConfigFile()
    {
        var configured = Folder("from-config");
        Config(configured);

        CollectionAssert.AreEqual(new[] { configured }, Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void GlobalPackages_ConfigPathsCanBeRelativeToTheConfigAndUseVariables()
    {
        _environment["CACHE_NAME"] = "from-variable";
        var configured = Folder("from-variable");
        Config("%CACHE_NAME%");

        CollectionAssert.AreEqual(new[] { configured }, Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void GlobalPackages_DamagedConfigFallsBackToTheDefault()
    {
        var expected = Folder("home", ".nuget", "packages");
        File.WriteAllText(ConfigFile, "<configuration><oops");

        CollectionAssert.AreEqual(new[] { expected }, Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void GlobalPackages_DefaultFolderLinkedToTheConfiguredOneIsListedOnce()
    {
        _environment["NUGET_PACKAGES"] = Folder("moved");
        Folder("home", ".nuget");
        FolderLink.Create(Path.Combine(_root.Path, "home", ".nuget", "packages"), _environment["NUGET_PACKAGES"]);

        CollectionAssert.AreEqual(new[] { _environment["NUGET_PACKAGES"] }, Locations().GetGlobalPackagesFolders().ToArray());
    }

    [TestMethod]
    public void HttpCache_EnvironmentVariableComesFirst()
    {
        var expected = Folder("data", "NuGet", "v3-cache");
        _environment["NUGET_HTTP_CACHE_PATH"] = Folder("http");

        CollectionAssert.AreEqual(new[] { _environment["NUGET_HTTP_CACHE_PATH"], expected }, Locations().GetHttpCacheFolders().ToArray());
    }

    private string ConfigFile => Path.Combine(_root.Path, "NuGet.Config");

    private NuGetLocations Locations() =>
        new(_environment.GetValueOrDefault, Path.Combine(_root.Path, "home"), ConfigFile, Path.Combine(_root.Path, "data"));

    private string Folder(params string[] parts) => Directory.CreateDirectory(Path.Combine([_root.Path, .. parts])).FullName;

    private void Config(string globalPackagesFolder) => File.WriteAllText(
        ConfigFile,
        $"""<configuration><config><add key="globalPackagesFolder" value="{globalPackagesFolder}" /></config></configuration>""");
}
