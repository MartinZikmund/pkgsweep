using PkgSweep.Core.NuGet;

namespace PkgSweep.Tests.NuGet;

[TestClass]
public sealed class HttpCacheFolderTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void FindStale_FindsCachedFilesOlderThanADay()
    {
        var old = Write("nupkg_moq.4.20.72.dat", hoursOld: 25);
        var interrupted = Write("nupkg_serilog.4.0.0.dat-new", hoursOld: 25);
        Write("list_moq_index.dat", hoursOld: 23);

        var stale = HttpCacheFolder.FindStale(_root.Path, Now);

        CollectionAssert.AreEquivalent(new[] { old, interrupted }, stale.Select(f => f.Path).ToArray());
        Assert.IsTrue(stale.All(f => f.Size == 7));
    }

    [TestMethod]
    public void FindStale_IgnoresFilesNuGetDidNotWrite()
    {
        Write("taxes.xlsx", hoursOld: 1000);

        Assert.IsEmpty(HttpCacheFolder.FindStale(_root.Path, Now));
    }

    [TestMethod]
    public void FindStale_MissingRootIsAnEmptyCache() =>
        Assert.IsEmpty(HttpCacheFolder.FindStale(Path.Combine(_root.Path, "nope"), Now));

    private string Write(string name, int hoursOld)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.Path, "670c1461c29885f9aa22c281d8b7da90845b38e4$ps_api.nuget.org_v3_index.json"));
        var path = Path.Combine(folder.FullName, name);
        File.WriteAllText(path, "content");
        File.SetLastWriteTimeUtc(path, Now.AddHours(-hoursOld).UtcDateTime);
        return path;
    }
}
