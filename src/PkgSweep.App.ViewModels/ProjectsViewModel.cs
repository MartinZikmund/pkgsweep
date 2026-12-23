using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PkgSweep.Core;
using PkgSweep.Core.Projects;

namespace PkgSweep.App.ViewModels;

/// <summary>A folder that pkgsweep searches for projects.</summary>
public sealed record RootItem(string Folder, int ProjectCount, int ActiveCount, bool IsSearched, bool IsAvailable)
{
    public string Description => (IsAvailable, IsSearched) switch
    {
        (false, _) => $"Not available right now. {CleanupGroup.Count(ProjectCount, "project")} from the last search still count.",
        (_, false) => "Not searched yet",
        _ => $"{CleanupGroup.Count(ProjectCount, "project")}, {ActiveCount:N0} active in the last 30 days",
    };
}

/// <param name="pickFolder">Lets the user choose a folder, or returns null.</param>
/// <param name="changeProjects">Changes the saved list while no scan uses it, then scans again.</param>
public sealed partial class ProjectsViewModel(AppServices services, Func<Task<string?>> pickFolder, Func<Func<ProjectList, ProjectList>, Task> changeProjects) : ObservableObject
{
    private IReadOnlyList<string> _allSuggestions = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasRoots))]
    public partial IReadOnlyList<RootItem> Roots { get; private set; } = [];

    /// <summary>Folders that probably hold projects, but aren't searched yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSuggestions))]
    public partial IReadOnlyList<string> Suggestions { get; private set; } = [];

    [ObservableProperty]
    public partial string LastSearchText { get; private set; } = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    public partial string Error { get; private set; } = "";

    public bool HasError => Error.Length > 0;

    public bool HasRoots => Roots.Count > 0;

    public bool HasSuggestions => Suggestions.Count > 0;

    internal async Task LoadSuggestionsAsync()
    {
        _allSuggestions = await Task.Run(services.SuggestRoots);
        Show(await Task.Run(services.Projects.Load));
    }

    internal void Show(ProjectList list)
    {
        var now = services.Time.GetUtcNow();
        Roots =
        [
            .. list.Roots.Select(root =>
            {
                var projects = list.GetProjectsIn(root).ToList();
                return new RootItem(root, projects.Count, projects.Count(p => now - p.LastActive <= CleanupPlanner.DefaultActiveWithin), list.LastSearch is not null, Directory.Exists(root));
            }),
        ];
        Suggestions = [.. _allSuggestions.Where(s => !list.Covers(s))];
        LastSearchText = list.LastSearch is { } last ? $"Last searched {last.ToLocalTime():g}" : "";
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (await pickFolder() is { } folder)
        {
            await AddSuggestionAsync(folder);
        }
    }

    [RelayCommand]
    private Task AddSuggestionAsync(string folder) => ChangeAsync(list => list.AddRoot(folder));

    [RelayCommand]
    private Task RemoveAsync(RootItem root) => ChangeAsync(list => list.RemoveRoot(root.Folder) ?? list);

    [RelayCommand]
    private Task SearchAsync() => ChangeAsync(list => list with { LastSearch = null });

    private async Task ChangeAsync(Func<ProjectList, ProjectList> change)
    {
        Error = "";
        try
        {
            await changeProjects(change);
        }
        catch (Exception e) when (Errors.IsExpected(e))
        {
            Error = Errors.GetMessage(e);
        }
    }
}
