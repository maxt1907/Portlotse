using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Media.Imaging;
using Portlotse.App.Services;
using Portlotse.App.Views;
using Portlotse.Core.Settings;
using Portlotse.Windows.Shell;
using WinRT.Interop;
using Windows.Graphics;

namespace Portlotse.App;

public sealed partial class MainWindow : Window
{
    /// <summary>Minimum time between automatic re-checks on window activation.</summary>
    private static readonly TimeSpan RecheckThrottle = TimeSpan.FromSeconds(2);

    /// <summary>Size and position are saved once the window has not been moved or resized for this time.</summary>
    private static readonly TimeSpan SavePlacementDelay = TimeSpan.FromSeconds(1);

    /// <summary>Smallest window size in effective pixels.</summary>
    private const int MinimumWidth = 720;
    private const int MinimumHeight = 480;

    private readonly PrerequisiteMonitor _prerequisites;
    private readonly ThemeService _themeService;
    private readonly BackgroundMonitors _monitors;
    private readonly SettingsService _settings;
    private readonly DispatcherQueueTimer _savePlacementTimer;
    private readonly nint _handle;
    private WindowPlacement _placement;
    private string? _currentTag;
    private Type? _currentPage;

    public MainWindow(
        PrerequisiteMonitor prerequisites,
        ThemeService themeService,
        BackgroundMonitors monitors,
        SettingsService settings,
        DialogService dialogs,
        ILocalizer localizer,
        AppInfo appInfo)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(appInfo);
        _prerequisites = prerequisites;
        _themeService = themeService;
        _monitors = monitors;
        _settings = settings;

        InitializeComponent();

        Title = localizer.GetString("AppDisplayName");
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Tall;
        if (appInfo.IsDemo)
        {
            AppTitleBar.Subtitle = localizer.GetString("TitleBar_DemoSubtitle");
        }

        // Mica where supported (Windows 11); otherwise the opaque theme background from XAML stays. Screenshots do not
        // contain Mica.
        if (appInfo.Options.CaptureFolder is null && MicaController.IsSupported())
        {
            SystemBackdrop = new MicaBackdrop();
            RootGrid.Background = null;
        }

        _themeService.Attach(this);
        dialogs.Attach(RootGrid);

        // An unpackaged app gets neither the window/taskbar icon nor a title bar icon automatically.
        AppWindow.SetIcon(AppPaths.IconFile);
        AppTitleBar.IconSource = new ImageIconSource
        {
            ImageSource = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon-48.png"))),
        };
        RootGrid.Loaded += OnRootLoaded;

        _handle = WindowNative.GetWindowHandle(this);
        _savePlacementTimer = DispatcherQueue.CreateTimer();
        _savePlacementTimer.Interval = SavePlacementDelay;
        _savePlacementTimer.IsRepeating = false;
        _savePlacementTimer.Tick += OnSavePlacementTimer;
        _placement = RestorePlacement();
        _prerequisites.PropertyChanged += OnPrerequisitesChanged;
        Activated += OnActivated;
        Closed += OnClosed;
        AppWindow.Changed += OnAppWindowChanged;

        NavView.SelectedItem = NavView.MenuItems[0];
    }

    /// <summary>Shows the window in front of the others, also if it is hidden or minimized.</summary>
    public void BringToFront()
    {
        var presenter = AppWindow.Presenter as OverlappedPresenter;
        if (presenter?.State == OverlappedPresenterState.Minimized)
        {
            presenter.Restore();
        }

        // The monitor may have been removed while the window was hidden.
        if (DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.None) is null)
        {
            // A maximized window cannot be moved.
            presenter?.Restore();
            _placement = RestorePlacement();
        }

        AppWindow.Show();
        Activate();
        NativeWindow.BringToFront(_handle);

        // Restoring the maximized state already shows the window, before it reports changes.
        UpdateVisibility();
    }

    public void ShowAutoAttach() => NavView.SelectedItem = AutoAttachItem;

    /// <summary>The whole content of the window.</summary>
    internal FrameworkElement Root => RootGrid;

    /// <summary>Selects a page by the <c>Tag</c> of its navigation item.</summary>
    internal void ShowPage(string tag) =>
        NavView.SelectedItem = NavView.MenuItems.OfType<NavigationViewItem>().Single(i => i.Tag is string t && t == tag);

    /// <summary>Hides the window; <see cref="BringToFront"/> shows it again.</summary>
    public void HideToTray()
    {
        SavePlacement();
        AppWindow.Hide();
    }

    /// <summary>Saves size, position and maximized state now.</summary>
    public void SavePlacement()
    {
        _savePlacementTimer.Stop();
        _settings.Update(s => s with { Window = _placement });
    }

    /// <summary>Applies the saved size, position and state, and returns what is in effect.</summary>
    private WindowPlacement RestorePlacement()
    {
        if (_settings.Current.Window is not { } saved)
        {
            return ReadBounds();
        }

        // By index: enumerating the list fails in C#.
        var displays = DisplayArea.FindAll();
        var monitors = new List<MonitorArea>(displays.Count);
        for (var i = 0; i < displays.Count; i++)
        {
            var area = displays[i].WorkArea;
            monitors.Add(new MonitorArea(
                new PixelRect(area.X, area.Y, area.Width, area.Height),
                NativeWindow.GetMonitorScale(Win32Interop.GetMonitorFromDisplayId(displays[i].DisplayId)),
                displays[i].IsPrimary));
        }

        if (monitors.Count == 0)
        {
            return ReadBounds();
        }

        var bounds = saved.Fit(monitors, MinimumWidth, MinimumHeight);

        // Move first: arriving on a monitor with another scale resizes the window.
        AppWindow.Move(new PointInt32(bounds.X, bounds.Y));
        AppWindow.MoveAndResize(new RectInt32(bounds.X, bounds.Y, bounds.Width, bounds.Height));
        var placement = ReadBounds();
        if (saved.IsMaximized && AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.Maximize();
            placement = placement with { IsMaximized = true };
        }

        return placement;
    }

    private WindowPlacement ReadBounds()
    {
        var scale = NativeWindow.GetWindowScale(_handle);
        return new WindowPlacement(
            AppWindow.Position.X, AppWindow.Position.Y, AppWindow.Size.Width / scale, AppWindow.Size.Height / scale, IsMaximized: false);
    }

    /// <summary>Remembers the restored bounds; a minimized window keeps the previous state.</summary>
    private void TrackPlacement()
    {
        var placement = AppWindow.Presenter is not OverlappedPresenter presenter ? _placement : presenter.State switch
        {
            OverlappedPresenterState.Restored => ReadBounds(),
            OverlappedPresenterState.Maximized => _placement with { IsMaximized = true },
            _ => _placement,
        };
        if (placement != _placement)
        {
            _placement = placement;
            _savePlacementTimer.Stop();
            _savePlacementTimer.Start();
        }
    }

    private void OnSavePlacementTimer(DispatcherQueueTimer sender, object args) => SavePlacement();

    private void OnRootLoaded(object sender, RoutedEventArgs args)
    {
        RootGrid.Loaded -= OnRootLoaded;
        UpdateMinimumSize();

        // Raised when the window moves to a monitor with another scale.
        RootGrid.XamlRoot.Changed += (_, _) => UpdateMinimumSize();
    }

    /// <summary>The presenter expects physical pixels.</summary>
    private void UpdateMinimumSize()
    {
        if (AppWindow.Presenter is not OverlappedPresenter presenter || RootGrid.XamlRoot is null)
        {
            return;
        }

        var scale = RootGrid.XamlRoot.RasterizationScale;
        presenter.PreferredMinimumWidth = (int)Math.Ceiling(MinimumWidth * scale);
        presenter.PreferredMinimumHeight = (int)Math.Ceiling(MinimumHeight * scale);
    }

    private void OnNavigationSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItemContainer?.Tag is string tag)
        {
            _currentTag = tag;
            ShowCurrentPage(args.RecommendedNavigationTransitionInfo);
        }
    }

    private void ShowCurrentPage(NavigationTransitionInfo? transition = null)
    {
        var page = _currentTag switch
        {
            "Devices" => _prerequisites.IsReady ? typeof(DevicesPage) : typeof(SetupPage),
            "AutoAttach" => typeof(AutoAttachPage),
            "Settings" => typeof(SettingsPage),
            "About" => typeof(AboutPage),
            _ => null,
        };

        if (page is null || page == _currentPage)
        {
            return;
        }

        _currentPage = page;
        ContentFrame.Navigate(page, null, transition ?? new EntranceNavigationTransitionInfo());
        ContentFrame.BackStack.Clear();
    }

    private void OnPrerequisitesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PrerequisiteMonitor.IsReady))
        {
            ShowCurrentPage();
        }
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        // Returning to the window (e.g. after installing usbipd or WSL) re-runs the check while setup is needed.
        if (args.WindowActivationState == WindowActivationState.Deactivated
            || _prerequisites.IsReady
            || _prerequisites.IsChecking
            || DateTimeOffset.UtcNow - _prerequisites.LastCheck < RecheckThrottle)
        {
            return;
        }

        _ = _prerequisites.CheckAsync();
    }

    private void OnAppWindowChanged(AppWindow sender, AppWindowChangedEventArgs args)
    {
        UpdateVisibility();
        TrackPlacement();
    }

    /// <summary>Nobody sees the list while the window is hidden or minimized.</summary>
    private void UpdateVisibility() =>
        _monitors.IsWindowVisible = AppWindow.IsVisible && AppWindow.Presenter is not OverlappedPresenter { State: OverlappedPresenterState.Minimized };

    private void OnClosed(object sender, WindowEventArgs args)
    {
        SavePlacement();
        _prerequisites.PropertyChanged -= OnPrerequisitesChanged;
        Activated -= OnActivated;
        AppWindow.Changed -= OnAppWindowChanged;
    }
}
