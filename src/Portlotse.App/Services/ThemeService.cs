using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Portlotse.Core.Settings;
using Windows.UI.ViewManagement;

namespace Portlotse.App.Services;

/// <summary>
/// Applies the theme setting (System/Light/Dark) to the main window immediately, including the caption buttons.
/// With <see cref="AppTheme.System"/> it follows Windows theme changes live.
/// </summary>
public sealed class ThemeService : IDisposable
{
    private readonly SettingsService _settings;
    private readonly UISettings _uiSettings = new();
    private FrameworkElement? _root;
    private AppWindow? _appWindow;
    private DispatcherQueue? _dispatcher;

    public ThemeService(SettingsService settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _uiSettings.ColorValuesChanged += OnColorValuesChanged;
    }

    public AppTheme Theme => _settings.Current.Theme;

    /// <summary>The theme actually in effect (resolves <see cref="AppTheme.System"/>).</summary>
    public ElementTheme EffectiveTheme { get; private set; } = ElementTheme.Light;

    /// <summary>Connects the service to the window; call after the window content exists.</summary>
    public void Attach(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        _root = window.Content as FrameworkElement ?? throw new InvalidOperationException("The window has no content.");
        _appWindow = window.AppWindow;
        _dispatcher = DispatcherQueue.GetForCurrentThread();
        Apply();
    }

    /// <summary>Applies and saves the theme.</summary>
    public void SetTheme(AppTheme theme)
    {
        _settings.Update(s => s with { Theme = theme });
        Apply();
    }

    /// <inheritdoc />
    public void Dispose() => _uiSettings.ColorValuesChanged -= OnColorValuesChanged;

    private void OnColorValuesChanged(UISettings sender, object args)
    {
        // Raised on a background thread.
        _dispatcher?.TryEnqueue(() =>
        {
            if (Theme == AppTheme.System)
            {
                Apply();
            }
        });
    }

    private void Apply()
    {
        if (_root is null)
        {
            return;
        }

        EffectiveTheme = Theme switch
        {
            AppTheme.Light => ElementTheme.Light,
            AppTheme.Dark => ElementTheme.Dark,
            _ => IsSystemDark() ? ElementTheme.Dark : ElementTheme.Light,
        };

        // Set explicitly (not Default) so a live change of the Windows app mode is picked up immediately.
        _root.RequestedTheme = EffectiveTheme;

        if (_appWindow is not null)
        {
            _appWindow.TitleBar.PreferredTheme = EffectiveTheme == ElementTheme.Dark ? TitleBarTheme.Dark : TitleBarTheme.Light;
        }
    }

    private bool IsSystemDark()
    {
        // The Windows app mode is reflected in the system background color: dark mode has a dark background.
        var background = _uiSettings.GetColorValue(UIColorType.Background);
        return (5 * background.G) + (2 * background.R) + background.B <= 8 * 128;
    }
}
