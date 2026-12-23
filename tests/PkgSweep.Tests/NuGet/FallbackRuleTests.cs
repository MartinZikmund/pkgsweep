using NuGet.Versioning;
using PkgSweep.Core.NuGet;

namespace PkgSweep.Tests.NuGet;

[TestClass]
public sealed class FallbackRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    [DataRow("9.0.0 10.0.0", "9.0.0", DisplayName = "Older stable goes, versions compare as numbers")]
    [DataRow("1.0.0 2.0.0-beta.1", "", DisplayName = "Latest stable and a newer preview both stay")]
    [DataRow("1.0.0 2.0.0-beta.9 2.0.0-beta.10", "2.0.0-beta.9", DisplayName = "Only the newest preview stays")]
    [DataRow("2.0.0-rc.1 2.0.0", "2.0.0-rc.1", DisplayName = "A preview of a released version goes")]
    [DataRow("1.0.0-alpha.1 1.0.0-alpha.2", "1.0.0-alpha.1", DisplayName = "Without a stable version the newest preview stays")]
    [DataRow("1.0.0", "", DisplayName = "The only version stays")]
    public void SelectRemovable_KeepsLatestVersions(string cached, string expectedRemovable)
    {
        var packages = cached.Split(' ').Select(v => Package("moq", v, daysUnused: 365));

        Assert.AreEqual(expectedRemovable, Removable(packages));
    }

    [TestMethod]
    [DataRow(29, "")]
    [DataRow(31, "1.0.0")]
    public void SelectRemovable_KeepsOldVersionsUsedRecently(int daysUnused, string expectedRemovable) =>
        Assert.AreEqual(expectedRemovable, Removable([Package("moq", "1.0.0", daysUnused), Package("moq", "2.0.0", 365)]));

    [TestMethod]
    public void SelectRemovable_JudgesEachPackageIdSeparately() =>
        Assert.AreEqual("", Removable([Package("moq", "1.0.0", 365), Package("serilog", "4.0.0", 365)]));

    [TestMethod]
    [DataRow(PackageProtection.LocalSource)]
    [DataRow(PackageProtection.UnknownSource)]
    public void SelectRemovable_NeverPicksProtectedPackages(PackageProtection protection) =>
        Assert.AreEqual("", Removable([Package("moq", "1.0.0", 365, protection), Package("moq", "2.0.0", 365)]));

    private static string Removable(IEnumerable<CachedPackage> packages) =>
        string.Join(' ', FallbackRule.SelectRemovable(packages, Now, TimeSpan.FromDays(30)).Select(p => p.Version.ToString()));

    private static CachedPackage Package(string id, string version, int daysUnused, PackageProtection protection = PackageProtection.None) =>
        new(id, NuGetVersion.Parse(version), $"/cache/{id}/{version}", Now.AddDays(-daysUnused), protection);
}
