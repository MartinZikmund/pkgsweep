using NuGet.Versioning;
using PkgSweep.Core;
using PkgSweep.Core.Npm;
using PkgSweep.Core.NuGet;
using PkgSweep.Core.Projects;

namespace PkgSweep.Tests;

[TestClass]
public sealed class CleanupPlanTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

    [TestMethod]
    [DataRow(1, "http-old")]
    [DataRow(10, "http-old")]
    [DataRow(11, "http-old http-new")]
    [DataRow(21, "http-old http-new npm")]
    [DataRow(31, "http-old http-new npm package-200")]
    [DataRow(41, "http-old http-new npm package-200 tool-100")]
    [DataRow(1000, "http-old http-new npm package-200 tool-100 package-50")]
    public void LimitTo_TakesDownloadsFirst_ThenTheLeastRecentlyUsed(int bytes, string expected)
    {
        CleanupPlan plan = new(
            new([new("/packages", 5, 0, [Package("package-50", 50), Package("package-200", 200)], 0)], [new("/http", [File("http-new", 2), File("http-old", 9)])], KnowsProjects: true),
            [new("/npm", true, [File("npm", 40)], [new("tool-100", 10, Now.AddDays(-100))], 0, 0)]);

        var limited = plan.LimitTo(bytes);

        CollectionAssert.AreEquivalent(expected.Split(' '), Names(limited));
        Assert.AreEqual(expected.Split(' ').Length * 10, limited.RemovableBytes);
    }

    [TestMethod]
    public void LimitTo_CountsLeftoversFirst_BecauseTheyAlwaysGo()
    {
        CleanupPlan plan = new(new([new("/packages", 5, 0, [Package("package", 50)], LeftoverBytes: 30)], [], KnowsProjects: true), []);

        Assert.IsEmpty(Names(plan.LimitTo(30)));
        Assert.HasCount(1, Names(plan.LimitTo(31)));
    }

    private static string[] Names(CleanupPlan plan) =>
    [
        .. plan.NuGet.HttpCaches.SelectMany(c => c.Stale).Select(f => f.Path),
        .. plan.Npm.SelectMany(n => n.Files).Select(f => f.Path),
        .. plan.Npm.SelectMany(n => n.Tools).Select(t => t.Path),
        .. plan.NuGet.Packages.SelectMany(p => p.Removable).Select(p => p.Package.Id),
    ];

    private static CachedFile File(string name, int daysOld) => new(name, 10, Now.AddDays(-daysOld));

    private static RemovablePackage Package(string id, int daysUnused) =>
        new(new(id, NuGetVersion.Parse("1.0.0"), $"/packages/{id}/1.0.0", Now.AddDays(-daysUnused), PackageProtection.None), 10, RemovalReason.NotNeeded);
}
