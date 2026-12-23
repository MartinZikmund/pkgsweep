using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Views;

public sealed partial class ConfirmContent : UserControl
{
    public ConfirmContent(ConfirmRequest request)
    {
        Groups = request.Groups;
        InitializeComponent();
    }

    public IReadOnlyList<string> Groups { get; }
}
