using PkgSweep.App.ViewModels;
using PkgSweep.Core;
using PkgSweep.Tests.NuGet;

namespace PkgSweep.Tests.App;

[TestClass]
public sealed class CleanupViewModelTests
{
    private readonly AppFixture _app = new();
    private readonly List<ConfirmRequest> _questions = [];
    private bool _answer = true;

    [TestCleanup]
    public void Cleanup() => _app.Dispose();

    [TestMethod]
    public async Task Refresh_ShowsWhatCanGo_InGroups()
    {
        _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        _app.WriteOldDownload(5000);
        _app.Npm.Write("old", AppFixture.Old);

        var viewModel = await CreateAsync();

        Assert.AreEqual(CleanupState.Ready, viewModel.State);
        CollectionAssert.AreEquivalent(
            new[] { GroupKind.OldVersions, GroupKind.NuGetDownloads, GroupKind.NpmDownloads },
            viewModel.Groups.Select(g => g.Kind).ToArray());
        Assert.AreEqual("moq", viewModel.Groups.Single(g => g.Kind == GroupKind.OldVersions).Items.Single().Name);
        Assert.AreEqual(viewModel.Groups.Sum(g => g.Bytes), viewModel.SelectedBytes);
        Assert.IsTrue(viewModel.CleanCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Refresh_MeasuresEverything_ForTheStorageBar()
    {
        _app.WritePackage("moq", "1.0.0");
        var kept = _app.WritePackage("moq", "2.0.0");
        _app.WriteOldDownload(5000);

        var viewModel = await CreateAsync();

        Assert.AreEqual(viewModel.SelectedBytes, viewModel.Segments.Single(s => s.IsRemovable).Bytes);
        Assert.AreEqual(FolderStats.Measure(kept).Size, viewModel.Segments.Single(s => s.Name == "NuGet").Bytes);
        Assert.AreEqual(viewModel.Segments.Sum(s => s.Bytes), viewModel.TotalBytes);
    }

    [TestMethod]
    public async Task DeselectedGroups_CountAsKept_AndStay()
    {
        var package = _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        _app.WriteOldDownload(5000);
        var viewModel = await CreateAsync();
        var total = viewModel.TotalBytes;

        viewModel.Groups.Single(g => g.Kind == GroupKind.OldVersions).IsSelected = false;

        Assert.AreEqual(5000, viewModel.SelectedBytes);
        Assert.AreEqual(total, viewModel.Segments.Sum(s => s.Bytes));

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.IsTrue(Directory.Exists(package));
        Assert.IsEmpty(Directory.GetFileSystemEntries(_app.HttpCache));
    }

    [TestMethod]
    public async Task Clean_DeletesAfterConfirmation_AndShowsTheResult()
    {
        var old = _app.WritePackage("moq", "1.0.0");
        var latest = _app.WritePackage("moq", "2.0.0");
        var viewModel = await CreateAsync();
        var expected = viewModel.SelectedBytes;

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.AreEqual(expected, _questions.Single().Bytes);
        Assert.IsFalse(Directory.Exists(old));
        Assert.IsTrue(Directory.Exists(latest));
        Assert.AreEqual(expected, viewModel.FreedBytes);
        Assert.AreEqual(NoticeKind.Success, viewModel.Notice?.Kind);
        Assert.AreEqual(CleanupState.Ready, viewModel.State);
        Assert.IsEmpty(viewModel.Groups);
        Assert.IsFalse(viewModel.CleanCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Clean_DeletesNothing_WhenTheUserSaysNo()
    {
        var old = _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        var viewModel = await CreateAsync();
        _answer = false;

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.HasCount(1, _questions);
        Assert.IsTrue(Directory.Exists(old));
        Assert.IsNull(viewModel.Notice);
    }

    [TestMethod]
    public async Task Clean_DeletesNothing_WhileAnotherCleanupRuns()
    {
        var old = _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        var viewModel = await CreateAsync();

        using (CleanupLock.TryTake(_app.LockFile))
        {
            await viewModel.CleanCommand.ExecuteAsync(null);
        }

        Assert.IsTrue(Directory.Exists(old));
        Assert.AreEqual(NoticeKind.Warning, viewModel.Notice?.Kind);
        Assert.AreEqual(CleanupState.Ready, viewModel.State);
    }

    [TestMethod]
    public async Task Clean_ChecksAgainFirst_WhenThePreviewIsOld()
    {
        _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        var viewModel = await CreateAsync();
        var needed = _app.WritePackage("serilog", "1.0.0");
        _app.WritePackage("serilog", "2.0.0");
        var before = viewModel.SelectedBytes;
        _app.Time.Now += TimeSpan.FromMinutes(11);

        await viewModel.CleanCommand.ExecuteAsync(null);

        Assert.IsGreaterThan(before, _questions.Single().Bytes);
        Assert.IsFalse(Directory.Exists(needed));
    }

    [TestMethod]
    public async Task Refresh_KeepsTheSelection()
    {
        _app.WritePackage("moq", "1.0.0");
        _app.WritePackage("moq", "2.0.0");
        _app.WriteOldDownload(5000);
        var viewModel = await CreateAsync();
        viewModel.Groups.Single(g => g.Kind == GroupKind.NuGetDownloads).IsSelected = false;

        await viewModel.RefreshAsync();

        Assert.IsFalse(viewModel.Groups.Single(g => g.Kind == GroupKind.NuGetDownloads).IsSelected);
        Assert.IsTrue(viewModel.Groups.Single(g => g.Kind == GroupKind.OldVersions).IsSelected);
    }

    [TestMethod]
    public async Task Leftovers_AlwaysGo()
    {
        PackageFiles.Write(Path.Combine(_app.Packages, ".pkgsweep-trash"), "leftover", "1.0.0");

        var group = (await CreateAsync()).Groups.Single();

        Assert.AreEqual(GroupKind.Leftovers, group.Kind);
        Assert.IsFalse(group.CanDeselect);
    }

    [TestMethod]
    public async Task NeedsProjects_UntilAFolderIsAdded()
    {
        var viewModel = await CreateAsync();
        Assert.IsTrue(viewModel.NeedsProjects);

        _app.Projects.Save(_app.Projects.Load().AddRoot(_app.CreateFolder("dev")));
        await viewModel.RefreshAsync();

        Assert.IsFalse(viewModel.NeedsProjects);
    }

    [TestMethod]
    public async Task Refresh_ExplainsWhatWentWrong()
    {
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(_app.LockFile)!, "projects.json"), "not json");

        var viewModel = await CreateAsync();

        Assert.AreEqual(CleanupState.Failed, viewModel.State);
        Assert.AreEqual(NoticeKind.Error, viewModel.Notice?.Kind);
        Assert.IsFalse(viewModel.CleanCommand.CanExecute(null));
        Assert.IsTrue(viewModel.RefreshCommand.CanExecute(null));
    }

    private async Task<CleanupViewModel> CreateAsync()
    {
        CleanupViewModel viewModel = new(_app.CreateServices(), request =>
        {
            _questions.Add(request);
            return Task.FromResult(_answer);
        });
        await viewModel.RefreshAsync();
        return viewModel;
    }
}
