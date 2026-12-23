using CommunityToolkit.Mvvm.ComponentModel;
using PkgSweep.Core.Projects;

namespace PkgSweep.App.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _services;

    /// <param name="confirm">Asks the user whether to delete. Nothing is deleted without a yes.</param>
    /// <param name="pickFolder">Lets the user choose a folder, or returns null.</param>
    public MainViewModel(AppServices services, Func<ConfirmRequest, Task<bool>> confirm, Func<Task<string?>> pickFolder)
    {
        _services = services;
        Cleanup = new(services, confirm);
        Projects = new(services, pickFolder, ChangeProjectsAsync);
        Cleanup.ProjectsUpdated += Projects.Show;
    }

    public CleanupViewModel Cleanup { get; }

    public ProjectsViewModel Projects { get; }

    public Task StartAsync() => Task.WhenAll(Cleanup.RefreshAsync(), LoadSuggestionsAsync());

    private async Task LoadSuggestionsAsync()
    {
        try
        {
            await Projects.LoadSuggestionsAsync();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // Suggestions are optional, and the scan reports a damaged project list.
        }
    }

    private async Task ChangeProjectsAsync(Func<ProjectList, ProjectList> change)
    {
        await Cleanup.StopScanAsync();
        var list = change(_services.Projects.Load());
        _services.Projects.Save(list);
        Projects.Show(list);
        await Cleanup.RefreshAsync();
    }
}
