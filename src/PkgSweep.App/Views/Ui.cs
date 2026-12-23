using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Views;

/// <summary>Functions for bindings.</summary>
internal static class Ui
{
    public static Visibility ShowIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility HideIf(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static InfoBarSeverity GetSeverity(Notice? notice) => notice?.Kind switch
    {
        NoticeKind.Success => InfoBarSeverity.Success,
        NoticeKind.Warning => InfoBarSeverity.Warning,
        NoticeKind.Error => InfoBarSeverity.Error,
        _ => InfoBarSeverity.Informational,
    };

    public static string GetTitle(Notice? notice) => notice?.Title ?? "";

    public static string GetText(Notice? notice) => notice?.Text ?? "";
}
