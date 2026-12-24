using Microsoft.UI.Xaml.Navigation;
using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Views;

public sealed partial class ProjectsPage : Page
{
    public ProjectsPage() => InitializeComponent();

    public ProjectsViewModel ViewModel { get; private set; } = null!;

    internal static string GetRemoveName(string folder) => $"Remove {folder}";

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ViewModel = (ProjectsViewModel)e.Parameter;
        Bindings.Update();
    }

    private void OnRemove(object sender, RoutedEventArgs e) => ViewModel.RemoveCommand.Execute(((Button)sender).CommandParameter);

    private void OnAddSuggestion(object sender, RoutedEventArgs e) => ViewModel.AddSuggestionCommand.Execute(((Button)sender).CommandParameter);
}
