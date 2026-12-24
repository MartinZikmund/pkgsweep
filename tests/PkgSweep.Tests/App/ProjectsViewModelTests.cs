using PkgSweep.App.ViewModels;
using PkgSweep.Tests.Projects;

namespace PkgSweep.Tests.App;

[TestClass]
public sealed class ProjectsViewModelTests
{
    private readonly AppFixture _app = new();
    private string? _picked;

    [TestCleanup]
    public void Cleanup() => _app.Dispose();

    [TestMethod]
    public async Task Add_SavesTheFolder_AndSearchesIt()
    {
        _picked = _app.CreateFolder("dev");
        ProjectFiles.Write(Path.Combine(_picked, "app"), AppFixture.Now);
        var main = await CreateAsync();

        await main.Projects.AddCommand.ExecuteAsync(null);

        CollectionAssert.AreEqual(new[] { _picked }, _app.Projects.Load().Roots.ToArray());
        Assert.AreEqual(1, main.Projects.Roots.Single().ProjectCount);
        Assert.IsFalse(main.Cleanup.NeedsProjects);
    }

    [TestMethod]
    public async Task Add_DoesNothing_WhenNoFolderIsPicked()
    {
        var main = await CreateAsync();

        await main.Projects.AddCommand.ExecuteAsync(null);

        Assert.IsEmpty(_app.Projects.Load().Roots);
    }

    [TestMethod]
    public async Task Remove_ForgetsTheFolder_ButDoesNotTouchIt()
    {
        _picked = _app.CreateFolder("dev");
        var main = await CreateAsync();
        await main.Projects.AddCommand.ExecuteAsync(null);

        await main.Projects.RemoveCommand.ExecuteAsync(main.Projects.Roots.Single());

        Assert.IsEmpty(main.Projects.Roots);
        Assert.IsEmpty(_app.Projects.Load().Roots);
        Assert.IsTrue(Directory.Exists(_picked));
    }

    [TestMethod]
    public async Task Suggestions_LeaveOutFoldersThatAreAlreadySearched()
    {
        var added = _app.CreateFolder("dev");
        var inside = _app.CreateFolder(Path.Combine("dev", "work"));
        var other = _app.CreateFolder("other");
        _app.SuggestedRoots.AddRange([added, inside, other]);
        var main = await CreateAsync();
        Assert.HasCount(3, main.Projects.Suggestions);

        await main.Projects.AddSuggestionCommand.ExecuteAsync(added);

        CollectionAssert.AreEqual(new[] { other }, main.Projects.Suggestions.ToArray());
    }

    [TestMethod]
    public async Task Search_FindsNewProjects()
    {
        _picked = _app.CreateFolder("dev");
        var main = await CreateAsync();
        await main.Projects.AddCommand.ExecuteAsync(null);
        ProjectFiles.Write(Path.Combine(_picked, "new"), AppFixture.Now);

        await main.Projects.SearchCommand.ExecuteAsync(null);

        Assert.AreEqual(1, main.Projects.Roots.Single().ProjectCount);
    }

    [TestMethod]
    public async Task Roots_SayWhenAFolderIsNotAvailable()
    {
        _picked = _app.CreateFolder("dev");
        var main = await CreateAsync();
        await main.Projects.AddCommand.ExecuteAsync(null);
        Directory.Delete(_picked);

        await main.Projects.SearchCommand.ExecuteAsync(null);

        Assert.IsFalse(main.Projects.Roots.Single().IsAvailable);
    }

    [TestMethod]
    public async Task Add_ExplainsWhatWentWrong_WhenTheListIsDamaged()
    {
        _picked = _app.CreateFolder("dev");
        _app.DamageProjects();
        var main = await CreateAsync();

        await main.Projects.AddCommand.ExecuteAsync(null);

        Assert.Contains("damaged", main.Projects.Error);
        Assert.IsEmpty(main.Projects.Roots);
    }

    private async Task<MainViewModel> CreateAsync()
    {
        MainViewModel main = new(_app.CreateServices(), _ => Task.FromResult(false), () => Task.FromResult(_picked));
        await main.StartAsync();
        return main;
    }
}
