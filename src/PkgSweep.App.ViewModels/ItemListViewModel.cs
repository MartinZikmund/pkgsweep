using CommunityToolkit.Mvvm.ComponentModel;

namespace PkgSweep.App.ViewModels;

/// <summary>The packages or tools of one group, with a search.</summary>
public sealed partial class ItemListViewModel(CleanupGroup group) : ObservableObject
{
    public CleanupGroup Group => group;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Items), nameof(IsEmpty))]
    public partial string Search { get; set; } = "";

    public IReadOnlyList<CleanupItem> Items => Search.Trim() is { Length: > 0 } search
        ? [.. group.Items.Where(i => $"{i.Name} {i.Version}".Contains(search, StringComparison.OrdinalIgnoreCase))]
        : group.Items;

    public bool IsEmpty => Items.Count == 0;
}
