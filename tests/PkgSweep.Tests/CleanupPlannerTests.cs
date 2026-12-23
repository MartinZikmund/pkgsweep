using PkgSweep.Core;
using PkgSweep.Core.Projects;
using PkgSweep.Tests.Npm;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests;

[TestClass]
public sealed class CleanupPlannerTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = Now.AddDays(-100);

    private readonly TempFolder _root = new();

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    [DataRow(true, 7 * 24 * 60)]
    [DataRow(false, 10)]
    public void SearchIntervalBeforeCleanup_IsShort_WhenTheDriveDoesNotRecordAccessTimes(bool recorded, int minutes)
    {
        PackageFiles.Write(Path.Combine(_root.Path, "home", ".nuget", "packages"), "moq", "1.0.0");

        Assert.AreEqual(TimeSpan.FromMinutes(minutes), Create(recorded).SearchIntervalBeforeCleanup);
    }

    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void Create_PlansOnlyTheChosenCaches(bool nuget, bool npm)
    {
        var packages = Path.Combine(_root.Path, "home", ".nuget", "packages");
        PackageFiles.Write(packages, "moq", "1.0.0", accessed: Old, written: Old);
        PackageFiles.Write(packages, "moq", "2.0.0", accessed: Old, written: Old);
        new NpmFiles(Path.Combine(_root.Path, "npm")).Write("old", Old);

        var plan = Create().Create([], new(nuget, npm));

        Assert.AreEqual(nuget, plan.NuGet.RemovableBytes > 0);
        Assert.AreEqual(npm, plan.Npm.Sum(n => n.RemovableBytes) > 0);
    }

    [TestMethod]
    public void UpdateProjects_SearchesAndRemembersTheResult()
    {
        ProjectStore store = new(Path.Combine(_root.Path, "projects.json"));
        var projects = Directory.CreateDirectory(Path.Combine(_root.Path, "dev")).FullName;
        store.Save(store.Load().AddRoot(projects));
        var searches = 0;

        var first = Create().UpdateProjects(CleanupPlanner.SearchInterval, () => searches++);
        var second = Create().UpdateProjects(CleanupPlanner.SearchInterval, () => searches++);

        Assert.IsTrue(first.Searched);
        Assert.IsFalse(second.Searched);
        Assert.AreEqual(1, searches);
        Assert.AreEqual(new DateTimeOffset(Now), store.Load().LastSearch);
    }

    private CleanupPlanner Create(bool accessTimesRecorded = true) => new(
        new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, "NuGet.Config"), Path.Combine(_root.Path, "data")),
        new(_ => null, Path.Combine(_root.Path, "home"), Path.Combine(_root.Path, ".npmrc"), null, Path.Combine(_root.Path, "npm")),
        new(Path.Combine(_root.Path, "projects.json")),
        new FixedTime(Now),
        _ => accessTimesRecorded);
}
