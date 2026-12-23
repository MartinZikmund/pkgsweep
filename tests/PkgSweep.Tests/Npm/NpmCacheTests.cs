using PkgSweep.Core.Npm;

namespace PkgSweep.Tests.Npm;

[TestClass]
public sealed class NpmCacheTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Old = Now.AddDays(-31);
    private static readonly DateTime Recent = Now.AddDays(-29);
    private readonly TempFolder _root = new();
    private NpmFiles _npm = null!;

    [TestInitialize]
    public void Initialize() => _npm = new(_root.Path);

    [TestCleanup]
    public void Cleanup() => _root.Dispose();

    [TestMethod]
    public void OldEntriesGoTogetherWithTheirContent()
    {
        var old = _npm.Write("old", Old);
        _npm.Write("recent", Recent);

        AssertRemovable(old.Index, old.Content);
    }

    [TestMethod]
    public void ContentSharedWithARecentEntryStays()
    {
        var old = _npm.Write("old", Old, "same");
        _npm.Write("recent", Recent, "same");

        AssertRemovable(old.Index);
    }

    [TestMethod]
    public void OnlyTheLastEntryOfAKeyCounts()
    {
        var before = _npm.Write("package", Old, "version 1");
        _npm.Write("package", Recent, "version 2");

        AssertRemovable(before.Content);
    }

    [TestMethod]
    public void DeletedEntriesDoNotKeepContent()
    {
        var file = _npm.Write("package", Old);
        _npm.AddEntry("package", Recent, integrity: null);

        AssertRemovable(file.Index, file.Content);
    }

    [TestMethod]
    public void AnIndexFileWithARecentEntryStays_WithEverythingItMentions()
    {
        _npm.Write("old", Old);
        _npm.AddEntry("collision", Recent, NpmFiles.Integrity("other"), bucketOf: "old");

        AssertRemovable();
    }

    [TestMethod]
    public void ContentWithoutAnEntryStaysForADay_BecauseNpmWritesItFirst()
    {
        var abandoned = _npm.WriteContent("abandoned", Now.AddHours(-25));
        _npm.WriteContent("being installed", Now.AddHours(-23));

        AssertRemovable(abandoned);
    }

    [TestMethod]
    public void DamagedLinesAreIgnored_LikeNpmDoes()
    {
        var recent = _npm.Write("package", Recent);
        File.AppendAllText(recent.Index, "\n0123456789\t{\"key\":\"package\",\"integ");
        File.SetLastWriteTimeUtc(recent.Index, Recent);

        AssertRemovable();
    }

    [TestMethod]
    public void AbandonedTemporaryFilesGoAfterADay()
    {
        var folder = Directory.CreateDirectory(Path.Combine(_root.Path, "_cacache", "tmp")).FullName;
        foreach (var (name, hours) in new[] { ("old", 25), ("new", 23) })
        {
            File.WriteAllText(Path.Combine(folder, name), "content");
            File.SetLastWriteTimeUtc(Path.Combine(folder, name), Now.AddHours(-hours));
        }

        AssertRemovable(Path.Combine(folder, "old"));
    }

    [TestMethod]
    [DataRow("index-v6")]
    [DataRow("content-v3")]
    public void AnUnknownCacheFormatIsNotTouched(string folder)
    {
        _npm.Write("old", Old);
        Directory.CreateDirectory(Path.Combine(_root.Path, "_cacache", folder));

        var plan = Plan();

        Assert.IsFalse(plan.IsKnownFormat);
        Assert.IsEmpty(plan.Files);
    }

    [TestMethod]
    public void ToolsNotUsedRecentlyGo()
    {
        var old = _npm.WriteTool("0123456789abcdef", Old);
        _npm.WriteTool("fedcba9876543210", Recent);
        Directory.CreateDirectory(Path.Combine(_root.Path, "_npx", "not-a-tool"));

        CollectionAssert.AreEqual(new[] { old }, Plan().Tools.Select(t => t.Path).ToArray());
    }

    [TestMethod]
    public void WithoutAccessTimes_ToolsStay()
    {
        _npm.WriteTool("0123456789abcdef", Old);

        var plan = NpmPlan.Create(_root.Path, new(Now), TimeSpan.FromDays(30), accessTimesRecorded: false);

        Assert.IsEmpty(plan.Tools);
        Assert.AreEqual(1, plan.UncheckedTools);
    }

    [TestMethod]
    public void Remove_DeletesWhatWasPlanned()
    {
        var old = _npm.Write("old", Old);
        var recent = _npm.Write("recent", Recent);
        var tool = _npm.WriteTool("0123456789abcdef", Old);
        var plan = Plan();

        var result = plan.Remove();

        Assert.AreEqual(plan.RemovableBytes, result.FreedBytes);
        Assert.AreEqual(0, result.Skipped);
        Assert.IsFalse(File.Exists(old.Index) || File.Exists(old.Content) || Directory.Exists(tool));
        Assert.IsTrue(File.Exists(recent.Index) && File.Exists(recent.Content));
        Assert.IsFalse(Directory.Exists(Path.Combine(_root.Path, ".pkgsweep-trash")));
    }

    [TestMethod]
    public void Remove_KeepsWhatChangedSinceTheScan()
    {
        var old = _npm.Write("old", Old);
        var tool = _npm.WriteTool("0123456789abcdef", Old);
        var plan = Plan();
        _npm.AddEntry("old", Now, NpmFiles.Integrity("old"));
        File.SetLastAccessTimeUtc(Path.Combine(tool, "package.json"), Now);

        plan.Remove();

        Assert.IsTrue(File.Exists(old.Index));
        Assert.IsTrue(Directory.Exists(tool));
    }

    [TestMethod]
    public void Remove_DeletesNothing_WhenAlreadyStopped()
    {
        var old = _npm.Write("old", Old);
        var tool = _npm.WriteTool("0123456789abcdef", Old);

        var result = Plan().Remove(cancellationToken: new(canceled: true));

        Assert.AreEqual((0L, 0), result);
        Assert.IsTrue(File.Exists(old.Index) && File.Exists(old.Content) && Directory.Exists(tool));
    }

    private NpmPlan Plan() => NpmPlan.Create(_root.Path, new(Now), TimeSpan.FromDays(30), accessTimesRecorded: true);

    private void AssertRemovable(params string[] expected)
    {
        var plan = Plan();
        Assert.IsTrue(plan.IsKnownFormat);
        CollectionAssert.AreEquivalent(expected, plan.Files.Select(f => f.Path).ToArray());
    }
}
