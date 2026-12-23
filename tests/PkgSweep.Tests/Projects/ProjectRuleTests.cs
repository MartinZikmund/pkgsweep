using NuGet.Versioning;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.Tests.Projects;

[TestClass]
public sealed class ProjectRuleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    public void KeepsWhatActiveProjectsUse_AndRemovesOtherVersions() =>
        Assert.AreEqual("moq/2.0.0", Removable([Package("moq/1.0.0"), Package("moq/2.0.0")], Project(daysInactive: 5, "moq/1.0.0")));

    [TestMethod]
    [DataRow(29, "")]
    [DataRow(31, "moq/1.0.0")]
    public void DormantProjectsDoNotKeepPackages(int daysInactive, string expected) =>
        Assert.AreEqual(expected, Removable([Package("moq/1.0.0")], Project(daysInactive, "moq/1.0.0")));

    [TestMethod]
    [DataRow(6, "")]
    [DataRow(8, "moq/2.0.0")]
    public void KeepsPackagesUsedInTheLastWeek(int daysUnused, string expected) =>
        Assert.AreEqual(expected, Removable([Package("moq/1.0.0"), Package("moq/2.0.0", daysUnused)], Project(5, "moq/1.0.0")));

    [TestMethod]
    public void PackagesNoProjectMentions_FollowTheFallbackRule() =>
        Assert.AreEqual(
            "uno.check/1.0.0",
            Removable([Package("moq/1.0.0"), Package("uno.check/1.0.0"), Package("uno.check/2.0.0"), Package("uno.sdk/3.0.0", daysUnused: 20), Package("uno.sdk/4.0.0")], Project(5, "moq/1.0.0")));

    [TestMethod]
    public void NeverRemovesProtectedPackages() =>
        Assert.AreEqual("", Removable([Package("moq/1.0.0") with { Protection = PackageProtection.LocalSource }], Project(90, "moq/1.0.0")));

    [TestMethod]
    public void WithoutProjects_UsesTheFallbackRule() =>
        Assert.AreEqual("moq/1.0.0", Removable([Package("moq/1.0.0"), Package("moq/2.0.0")]));

    [TestMethod]
    [DataRow(5, "moq/1.0.0", DisplayName = "An active project we can't read might need any version, so only fall back")]
    [DataRow(90, "moq/1.0.0 moq/3.0.0", DisplayName = "A dormant one doesn't matter")]
    public void UnreadableActiveProject_MakesTheRuleMoreCareful(int daysInactive, string expected)
    {
        var unreadable = new ProjectInfo("/broken/obj", Now.AddDays(-daysInactive), new HashSet<PackageKey>(), IsReadable: false);

        Assert.AreEqual(expected, Removable([Package("moq/1.0.0"), Package("moq/2.0.0"), Package("moq/3.0.0")], Project(5, "moq/2.0.0"), unreadable));
    }

    private static string Removable(IEnumerable<CachedPackage> packages, params ProjectInfo[] projects) =>
        string.Join(' ', ProjectRule.SelectRemovable(packages, projects, Now, TimeSpan.FromDays(30)).Select(p => $"{p.Package.Id}/{p.Package.Version}").Order());

    private static CachedPackage Package(string key, int daysUnused = 365)
    {
        var parts = key.Split('/');
        return new(parts[0], NuGetVersion.Parse(parts[1]), $"/cache/{key}", Now.AddDays(-daysUnused), PackageProtection.None);
    }

    private static ProjectInfo Project(int daysInactive, params string[] packages) =>
        new("/app/obj", Now.AddDays(-daysInactive), packages.Select(p => p.Split('/')).Select(p => new PackageKey(p[0], p[1])).ToHashSet());
}
