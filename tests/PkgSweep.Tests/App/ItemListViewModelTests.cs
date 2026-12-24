using PkgSweep.App.ViewModels;

namespace PkgSweep.Tests.App;

[TestClass]
public sealed class ItemListViewModelTests
{
    private readonly ItemListViewModel _viewModel = new(new(GroupKind.OldVersions, "Old versions", "", 60, [CreateItem("Moq"), CreateItem("Serilog"), CreateItem("Serilog.Sinks.Console")]));

    [TestMethod]
    public void ShowsEverything_WithoutASearch()
    {
        Assert.HasCount(3, _viewModel.Items);
        Assert.IsFalse(_viewModel.IsEmpty);
    }

    [TestMethod]
    [DataRow("serilog", 2)]
    [DataRow(" MOQ ", 1)]
    [DataRow("1.2", 3)]
    [DataRow("nothing", 0)]
    public void Search_LooksAtNamesAndVersions(string search, int expected)
    {
        _viewModel.Search = search;

        Assert.HasCount(expected, _viewModel.Items);
        Assert.AreEqual(expected == 0, _viewModel.IsEmpty);
    }

    private static CleanupItem CreateItem(string name) => new(name, "1.2.3", 20, AppFixture.Old, "");
}
