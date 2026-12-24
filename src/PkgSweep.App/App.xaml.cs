using Microsoft.UI.Windowing;
using PkgSweep.App.Views;
using Uno.Resizetizer;
using Windows.Graphics;
using Windows.Graphics.Display;

namespace PkgSweep.App;

public sealed partial class App : Application
{
    private const int Width = 1000;
    private const int Height = 760;
    private const int MinWidth = 560;
    private const int MinHeight = 480;
    private const double MaxScreenShare = 0.85;

    private Window? _window;

    public App()
    {
        InitializeComponent();
        if (Environment.GetCommandLineArgs().Contains("--light"))
        {
            RequestedTheme = ApplicationTheme.Light;
        }
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _window = new() { Title = "pkgsweep" };
#if DEBUG
        // The replacement, UseStudio, needs Hot Design, which this project turns off.
#pragma warning disable UNO0008
        _window.EnableHotReload();
#pragma warning restore UNO0008
#endif
        Shell shell = new(_window);
        shell.Loaded += (_, _) => SetSize(_window, shell.XamlRoot!);
        _window.Content = shell;
        _window.SystemBackdrop = new MicaBackdrop();
        _window.SetWindowIcon();
        _window.Activate();
    }

    private static void SetSize(Window window, XamlRoot root)
    {
        // The window works in physical pixels. The margin leaves space for the taskbar.
        var scale = root.RasterizationScale;
        var screen = DisplayInformation.GetForCurrentView();
#pragma warning disable Uno0001 // It works on all desktop systems
        var (screenWidth, screenHeight) = (screen.ScreenWidthInRawPixels, screen.ScreenHeightInRawPixels);
#pragma warning restore Uno0001
        if (OperatingSystem.IsMacOS() && screenWidth < screenHeight)
        {
            // Uno mixes them up there
            (screenWidth, screenHeight) = (screenHeight, screenWidth);
        }

        SizeInt32 size = new(
            (int)Math.Min(Width * scale, screenWidth * MaxScreenShare),
            (int)Math.Min(Height * scale, screenHeight * MaxScreenShare));
        if (OperatingSystem.IsMacOS())
        {
            KeepSize(window, size, root.Size.Width);
        }

        window.AppWindow.Resize(size);
        if (window.AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = (int)(MinWidth * scale);
            presenter.PreferredMinimumHeight = (int)(MinHeight * scale);
        }
    }

    // A frame from before the resize can bring the old size back: https://github.com/unoplatform/uno/issues/27130
    // Not needed anymore with Uno Platform 7.2.
    private static async void KeepSize(Window window, SizeInt32 size, double oldWidth)
    {
        window.SizeChanged += OnSizeChanged;
        await Task.Delay(TimeSpan.FromSeconds(5));
        window.SizeChanged -= OnSizeChanged;

        void OnSizeChanged(object sender, WindowSizeChangedEventArgs args)
        {
            if (args.Size.Width == oldWidth)
            {
                window.DispatcherQueue.TryEnqueue(() =>
                {
                    // The window itself already has the right size, and only a change counts
                    window.AppWindow.Resize(new(size.Width, size.Height - 1));
                    window.AppWindow.Resize(size);
                });
            }
        }
    }
}
