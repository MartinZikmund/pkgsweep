using Microsoft.UI.Xaml.Automation;
using PkgSweep.App.ViewModels;

namespace PkgSweep.App.Controls;

/// <summary>Shows how much of the caches can go, and which package managers use the rest.</summary>
public sealed partial class StorageBar : UserControl
{
    public static readonly DependencyProperty SegmentsProperty = DependencyProperty.Register(
        nameof(Segments), typeof(object), typeof(StorageBar), new(null, (d, _) => ((StorageBar)d).Update()));

    public StorageBar() => InitializeComponent();

    /// <summary>A list of <see cref="StorageSegment"/>.</summary>
    public object? Segments
    {
        get => GetValue(SegmentsProperty);
        set => SetValue(SegmentsProperty, value);
    }

    internal static Style GetStyle(SegmentKind kind) => (Style)Application.Current.Resources[$"{kind}SegmentStyle"];

    private void Update()
    {
        var segments = Segments as IReadOnlyList<StorageSegment> ?? [];
        EmptyTrack.Visibility = segments.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Bar.Children.Clear();
        Bar.ColumnDefinitions.Clear();
        var total = (double)segments.Sum(s => s.Bytes);
        foreach (var segment in segments)
        {
            Border part = new() { Style = GetStyle(segment.Kind), MinWidth = 2 };
            ToolTipService.SetToolTip(part, $"{segment.Name}: {segment.SizeText}");
            Grid.SetColumn(part, Bar.ColumnDefinitions.Count);
            Bar.ColumnDefinitions.Add(new() { Width = new(segment.Bytes / total, GridUnitType.Star) });
            Bar.Children.Add(part);
        }

        Legend.ItemsSource = segments;
        AutomationProperties.SetName(this, string.Join(", ", segments.Select(s => $"{s.Name} {s.SizeText}")));
    }
}
