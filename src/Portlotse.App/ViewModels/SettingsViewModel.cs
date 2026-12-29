using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Portlotse.App.Services;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;

namespace Portlotse.App.ViewModels;

/// <summary>Settings page. Every change is applied and saved immediately.</summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly SettingsService _settings;
    private readonly ThemeService _theme;
    private readonly AppLanguageService _language;
    private readonly AutostartManager _autostart;
    private readonly IAppLifetime _lifetime;
    private readonly ILocalizer _localizer;
    private readonly ILogger<SettingsViewModel> _logger;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly bool _isLoaded;

    public SettingsViewModel(
        SettingsService settings,
        ThemeService theme,
        AppLanguageService language,
        AutostartManager autostart,
        IAppLifetime lifetime,
        ILocalizer localizer,
        ILogger<SettingsViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(language);
        ArgumentNullException.ThrowIfNull(autostart);
        _settings = settings;
        _theme = theme;
        _language = language;
        _autostart = autostart;
        _lifetime = lifetime;
        _localizer = localizer;
        _logger = logger;

        var current = settings.Current;
        LanguageIndex = (int)current.Language;
        ThemeIndex = (int)current.Theme;
        PollingInterval = current.PollingIntervalSeconds;
        MinimizeToTray = current.MinimizeToTray;
        StartWithWindows = autostart.IsEnabled;
        StartMinimized = current.StartMinimized;
        StartWslAutomatically = current.StartWslAutomatically;
        ShowNotifications = current.ShowNotifications;
        IsRestartRequired = language.IsRestartRequired;
        _isLoaded = true;
        _settings.SaveFailed += OnSaveFailed;
    }

    /// <summary>Index into System/English/German (the order of <see cref="AppLanguage"/>).</summary>
    [ObservableProperty]
    public partial int LanguageIndex { get; set; }

    [ObservableProperty]
    public partial bool IsRestartRequired { get; private set; }

    /// <summary>Index into System/Light/Dark (the order of <see cref="AppTheme"/>).</summary>
    [ObservableProperty]
    public partial int ThemeIndex { get; set; }

    /// <summary>Seconds; <see cref="double.NaN"/> while the field is empty.</summary>
    [ObservableProperty]
    public partial double PollingInterval { get; set; }

    [ObservableProperty]
    public partial bool MinimizeToTray { get; set; }

    [ObservableProperty]
    public partial bool StartWithWindows { get; set; }

    [ObservableProperty]
    public partial bool StartMinimized { get; set; }

    [ObservableProperty]
    public partial bool StartWslAutomatically { get; set; }

    [ObservableProperty]
    public partial bool ShowNotifications { get; set; }

    [ObservableProperty]
    public partial string ErrorTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    public double MinimumPollingInterval { get; } = AppSettings.MinimumPollingInterval;

    public double MaximumPollingInterval { get; } = AppSettings.MaximumPollingInterval;

    partial void OnLanguageIndexChanged(int value)
    {
        if (_isLoaded && Enum.IsDefined((AppLanguage)value))
        {
            _settings.Update(s => s with { Language = (AppLanguage)value });
            IsRestartRequired = _language.IsRestartRequired;
        }
    }

    partial void OnThemeIndexChanged(int value)
    {
        if (_isLoaded && Enum.IsDefined((AppTheme)value))
        {
            _theme.SetTheme((AppTheme)value);
        }
    }

    partial void OnPollingIntervalChanged(double value)
    {
        if (!_isLoaded)
        {
            return;
        }

        if (double.IsNaN(value))
        {
            // The field was cleared. Not right away: the field ignores changes while it reports its own.
            _dispatcher.TryEnqueue(() => PollingInterval = _settings.Current.PollingIntervalSeconds);
            return;
        }

        _settings.Update(s => s with { PollingIntervalSeconds = (int)Math.Round(value) });
    }

    partial void OnMinimizeToTrayChanged(bool value)
    {
        if (_isLoaded)
        {
            _settings.Update(s => s with { MinimizeToTray = value });
        }
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        if (_isLoaded && value != _autostart.IsEnabled)
        {
            ShowAutostartError(_autostart.SetEnabled(value));
        }
    }

    partial void OnStartMinimizedChanged(bool value)
    {
        if (_isLoaded)
        {
            _settings.Update(s => s with { StartMinimized = value });
            ShowAutostartError(_autostart.Repair());
        }
    }

    partial void OnStartWslAutomaticallyChanged(bool value)
    {
        if (_isLoaded)
        {
            _settings.Update(s => s with { StartWslAutomatically = value });
        }
    }

    partial void OnShowNotificationsChanged(bool value)
    {
        if (_isLoaded)
        {
            _settings.Update(s => s with { ShowNotifications = value });
        }
    }

    [RelayCommand]
    private void RestartNow()
    {
        string reason;
        try
        {
            reason = _lifetime.Restart();
        }
        catch (Exception ex)
        {
            LogRestartFailed(ex);
            reason = ex.Message;
        }

        ShowError(_localizer.GetString("Settings_RestartFailedTitle"), reason);
    }

    private void ShowAutostartError(string? message)
    {
        if (message is not null)
        {
            ShowError(_localizer.GetString("Settings_AutostartFailedTitle"), message);

            // Back to what is actually registered, once the switch has finished its own change.
            _dispatcher.TryEnqueue(() => StartWithWindows = _autostart.IsEnabled);
        }
    }

    private void OnSaveFailed(object? sender, EventArgs e) => _dispatcher.TryEnqueue(() =>
        ShowError(_localizer.GetString("Settings_SaveFailedTitle"), _localizer.GetString("Settings_SaveFailedMessage")));

    private void ShowError(string title, string message)
    {
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Restarting failed")]
    private partial void LogRestartFailed(Exception exception);
}
