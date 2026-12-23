using PkgSweep.Core.NuGet;

namespace PkgSweep.Tests.NuGet;

[TestClass]
public sealed class GlobalPackagesFolderTests
{
    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void Scan_FindsEveryVersionOfEveryPackage()
    {
        PackageFiles.Write(_root.Path, "serilog", "4.0.0");
        PackageFiles.Write(_root.Path, "serilog", "4.1.0-dev-02302");
        var moq = PackageFiles.Write(_root.Path, "moq", "4.20.72");

        var packages = GlobalPackagesFolder.Scan(_root.Path);

        CollectionAssert.AreEquivalent(
            new[] { "serilog 4.0.0", "serilog 4.1.0-dev-02302", "moq 4.20.72" },
            packages.Select(p => $"{p.Id} {p.Version}").ToArray());
        Assert.AreEqual(moq, packages.Single(p => p.Id == "moq").Path);
    }

    [TestMethod]
    [DataRow("2026-03-01", "2026-02-01")]
    [DataRow("2026-02-01", "2026-03-01")]
    public void Scan_LastUsedIsTheNewerOfAccessAndWriteTime(string accessed, string written)
    {
        PackageFiles.Write(_root.Path, "moq", "4.20.72", accessed: Utc(accessed), written: Utc(written));

        var package = GlobalPackagesFolder.Scan(_root.Path).Single();

        Assert.AreEqual(new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero), package.LastUsed);
    }

    [TestMethod]
    [DataRow("https://api.nuget.org/v3/index.json", PackageProtection.None)]
    [DataRow("http://feed.example/v3/index.json", PackageProtection.None)]
    [DataRow(@"C:\feeds\local", PackageProtection.LocalSource)]
    [DataRow("/home/dev/feed", PackageProtection.LocalSource)]
    [DataRow("file:///home/dev/feed", PackageProtection.LocalSource)]
    [DataRow(null, PackageProtection.UnknownSource)]
    [DataRow("", PackageProtection.UnknownSource)]
    public void Scan_ProtectsPackagesThatCannotBeDownloadedAgain(string? source, PackageProtection expected)
    {
        PackageFiles.Write(_root.Path, "moq", "4.20.72", source);

        Assert.AreEqual(expected, GlobalPackagesFolder.Scan(_root.Path).Single().Protection);
    }

    [TestMethod]
    public void Scan_ProtectsPackagesWithDamagedOrMissingMetadata()
    {
        var damaged = PackageFiles.Write(_root.Path, "moq", "4.20.72");
        File.WriteAllText(Path.Combine(damaged, ".nupkg.metadata"), "{ not json");
        var missing = PackageFiles.Write(_root.Path, "serilog", "4.0.0");
        File.Delete(Path.Combine(missing, ".nupkg.metadata"));

        var packages = GlobalPackagesFolder.Scan(_root.Path);

        Assert.HasCount(2, packages);
        Assert.IsTrue(packages.All(p => p.Protection == PackageProtection.UnknownSource));
    }

    [TestMethod]
    public void Scan_DoesNotMakePackagesLookUsed()
    {
        PackageFiles.Write(_root.Path, "moq", "4.20.72");

        GlobalPackagesFolder.Scan(_root.Path);

        Assert.AreEqual(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), GlobalPackagesFolder.Scan(_root.Path).Single().LastUsed);
    }

    [TestMethod]
    public void Scan_IgnoresFoldersThatAreNotPackages()
    {
        PackageFiles.Write(_root.Path, "moq", "4.20.72");
        Directory.CreateDirectory(Path.Combine(_root.Path, "my-documents", "taxes"));
        PackageFiles.Write(_root.Path, ".tools", "1.0.0");

        Assert.AreEqual("moq", GlobalPackagesFolder.Scan(_root.Path).Single().Id);
    }

    [TestMethod]
    public void Scan_IgnoresPackagesBehindLinks()
    {
        using TempFolder outside = new();
        PackageFiles.Write(outside.Path, "moq", "1.0.0");
        FolderLink.Create(Path.Combine(_root.Path, "moq"), Path.Combine(outside.Path, "moq"));
        Directory.CreateDirectory(Path.Combine(_root.Path, "serilog"));
        FolderLink.Create(Path.Combine(_root.Path, "serilog", "1.0.0"), Path.Combine(outside.Path, "moq", "1.0.0"));

        Assert.IsEmpty(GlobalPackagesFolder.Scan(_root.Path));
    }

    [TestMethod]
    public void Scan_MissingRootIsAnEmptyCache() =>
        Assert.IsEmpty(GlobalPackagesFolder.Scan(Path.Combine(_root.Path, "nope")));

    private static DateTime Utc(string date) => DateTime.SpecifyKind(DateTime.Parse(date), DateTimeKind.Utc);
}
