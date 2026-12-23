using PkgSweep.Core;

namespace PkgSweep.Tests;

[TestClass]
public sealed class OtherCachesTests
{
    private readonly TempFolder _root = new();
    private readonly Dictionary<string, string> _environment = [];

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    [DataRow("Gradle", ".gradle/caches")]
    [DataRow("Maven", ".m2/repository")]
    [DataRow("Go modules", "go/pkg/mod")]
    [DataRow("Cargo", ".cargo/registry")]
    public void Find_LooksInTheHomeFolder(string name, string folder) => AssertFound(name, Folder("home", folder));

    [TestMethod]
    [DataRow("Gradle", "GRADLE_USER_HOME", "caches")]
    [DataRow("Go modules", "GOMODCACHE", "")]
    [DataRow("Go modules", "GOPATH", "pkg/mod")]
    [DataRow("Go builds", "GOCACHE", "")]
    [DataRow("Cargo", "CARGO_HOME", "registry")]
    [DataRow("pnpm", "PNPM_HOME", "store")]
    [DataRow("uv", "UV_CACHE_DIR", "")]
    public void Find_FollowsEnvironmentVariables(string name, string variable, string subfolder)
    {
        _environment[variable] = Folder("moved");

        AssertFound(name, Folder("moved", subfolder));
    }

    [TestMethod]
    public void Find_SkipsCachesThatDoNotExist() => Assert.IsEmpty(Find());

    private IReadOnlyList<OtherCache> Find() => new OtherCaches(_environment.GetValueOrDefault, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, "data")).Find();

    private void AssertFound(string name, string folder)
    {
        var cache = Assert.ContainsSingle(Find());
        Assert.AreEqual(name, cache.Name);
        Assert.AreEqual(folder, cache.Folder);
        Assert.AreNotEqual("", cache.HowToClean);
    }

    private string Folder(params string[] parts) => Path.TrimEndingDirectorySeparator(Directory.CreateDirectory(Path.GetFullPath(Path.Combine([_root.Path, .. parts]))).FullName);
}
