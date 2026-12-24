using Microsoft.UI.Xaml.Navigation;
using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Views;

public sealed partial class ItemListPage : Page
{
    public ItemListPage() => InitializeComponent();

    public ItemListViewModel ViewModel { get; private set; } = null!;

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        ViewModel = (ItemListViewModel)e.Parameter;
        Bindings.Update();
    }

    private void OnBack(object sender, RoutedEventArgs e) => Frame.GoBack();
}
