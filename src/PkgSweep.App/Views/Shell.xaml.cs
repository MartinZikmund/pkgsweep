using Microsoft.UI.Windowing;
using PkgSweep.App.ViewModels;
using PkgSweep.Core;
using Windows.Storage.Pickers;

namespace PkgSweep.App.Views;

public sealed partial class Shell : UserControl
{
    private readonly MainViewModel _viewModel;

    public Shell(Window window)
    {
        InitializeComponent();
        if (AppWindowTitleBar.IsCustomizationSupported())
        {
            window.ExtendsContentIntoTitleBar = true;
            window.SetTitleBar(AppTitleBar);
        }
        else
        {
            AppTitleBar.Visibility = Visibility.Collapsed;
        }

        _viewModel = new(CreateServices(), ConfirmAsync, PickFolderAsync);
        Loaded += OnLoaded;
    }

    private static AppServices CreateServices()
    {
#if DEBUG
        // Tries the app on a throwaway folder instead of the real caches.
        var arguments = Environment.GetCommandLineArgs();
        if (Array.IndexOf(arguments, "--root") is >= 0 and var index && index + 1 < arguments.Length)
        {
            return AppServices.ForFolder(arguments[index + 1], TimeProvider.System, AccessTimes.AreRecorded, () => [Path.Combine(arguments[index + 1], "code")]);
        }
#endif
        return AppServices.ForCurrentUser();
    }

    public void ShowProjects() => Navigation.SelectedItem = ProjectsItem;

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoaded;
        Navigation.SelectedItem = CleanupItem;
        await _viewModel.StartAsync();
    }

    private void OnSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem == ProjectsItem)
        {
            ContentFrame.Navigate(typeof(ProjectsPage), _viewModel.Projects);
        }
        else
        {
            ContentFrame.Navigate(typeof(CleanupPage), new CleanupPageArguments(_viewModel.Cleanup, ShowProjects));
        }
    }

    private async Task<bool> ConfirmAsync(ConfirmRequest request)
    {
        ContentDialog dialog = new()
        {
            XamlRoot = XamlRoot,
            Title = $"Delete {request.SizeText}?",
            Content = new ConfirmContent(request),
            PrimaryButtonText = "Delete",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        return await dialog.ShowAsync() == ContentDialogResult.Primary;
    }

    private static async Task<string?> PickFolderAsync()
    {
        FolderPicker picker = new() { SuggestedStartLocation = PickerLocationId.ComputerFolder };
        picker.FileTypeFilter.Add("*");
        return (await picker.PickSingleFolderAsync())?.Path;
    }
}
