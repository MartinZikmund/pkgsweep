using Microsoft.UI.Xaml.Navigation;
using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Views;

internal sealed record CleanupPageArguments(CleanupViewModel ViewModel, Action ShowProjects);

public sealed partial class CleanupPage : Page
{
    private Action? _showProjects;

    public CleanupPage() => InitializeComponent();

    public CleanupViewModel ViewModel { get; private set; } = null!;

    internal static string GetDetailsId(GroupKind kind) => $"{kind}Details";

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        (ViewModel, _showProjects) = (CleanupPageArguments)e.Parameter;
        Bindings.Update();
    }

    private void OnChooseFolders(object sender, RoutedEventArgs e) => _showProjects?.Invoke();

    private void OnShowDetails(object sender, RoutedEventArgs e) =>
        Frame.Navigate(typeof(ItemListPage), new ItemListViewModel((CleanupGroup)((HyperlinkButton)sender).CommandParameter));
}
