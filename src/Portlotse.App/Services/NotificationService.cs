using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;

namespace Portlotse.App.Services;

/// <summary>
/// Windows notifications about auto-attach. Without package identity, <see cref="AppNotificationManager"/> needs no
/// manifest and, in a self-contained app, no further package: <c>Register</c> writes the name, the icon and the program
/// to start on a click to <c>HKCU\Software\Classes</c>. It is not supported in an elevated process; then, and if it
/// fails, the tray icon shows the message.
/// </summary>
public sealed partial class NotificationService : IDisposable
{
    private readonly AutoAttachService _autoAttach;
    private readonly DeviceAliases _aliases;
    private readonly SettingsService _settings;
    private readonly TrayService _tray;
    private readonly ILocalizer _localizer;
    private readonly ILogger<NotificationService> _logger;
    private readonly bool _isDemo;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _isRegistered;

    public NotificationService(
        AppInfo appInfo,
        AutoAttachService autoAttach,
        DeviceAliases aliases,
        SettingsService settings,
        TrayService tray,
        ILocalizer localizer,
        ILogger<NotificationService> logger)
    {
        ArgumentNullException.ThrowIfNull(appInfo);
        _isDemo = appInfo.IsDemo;
        _autoAttach = autoAttach;
        _aliases = aliases;
        _settings = settings;
        _tray = tray;
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>The user clicked a notification. Raised on the UI thread.</summary>
    public event EventHandler? Clicked;

    public void Start()
    {
        _autoAttach.Notified += OnNotified;
        try
        {
            // The registration belongs to the program file, which the demo shares with the real app.
            if (_isDemo || !AppNotificationManager.IsSupported())
            {
                LogNotSupported();
                return;
            }

            // Before Register: otherwise every click would start another process.
            AppNotificationManager.Default.NotificationInvoked += OnInvoked;
            AppNotificationManager.Default.Register(_localizer.GetString("AppDisplayName"), new Uri(AppPaths.IconFile));
            _isRegistered = true;
            LogRegistered();
        }
        catch (Exception ex)
        {
            LogRegisterFailed(ex);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _autoAttach.Notified -= OnNotified;
        if (!_isRegistered)
        {
            return;
        }

        _isRegistered = false;
        try
        {
            // The registration in the registry stays, so clicking an old notification starts the app.
            AppNotificationManager.Default.Unregister();
            AppNotificationManager.Default.NotificationInvoked -= OnInvoked;
        }
        catch (Exception ex)
        {
            LogRegisterFailed(ex);
        }
    }

    private void OnInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) =>
        _dispatcher.TryEnqueue(() => Clicked?.Invoke(this, EventArgs.Empty));

    private void OnNotified(object? sender, AutoAttachNotice notice) => _dispatcher.TryEnqueue(() => Show(notice));

    private void Show(AutoAttachNotice notice)
    {
        if (!_settings.Current.ShowNotifications)
        {
            return;
        }

        try
        {
            var name = _aliases.NameOf(notice.Rule, notice.Device);
            var isError = notice.Kind == AutoAttachNoticeKind.Paused;
            var title = isError ? _localizer.Format("Notification_PausedTitle", name) : _localizer.Format("Notification_AttachedTitle", name);
            var message = isError
                ? _localizer.Format("Notification_PausedMessage", notice.Error is { } error ? _localizer.Describe(error) : string.Empty)
                : _localizer.GetString("Notification_AttachedMessage");
            Show(title, message, notice.Rule.Id.ToString("N"), isError);
        }
        catch (Exception ex)
        {
            LogShowFailed(ex);
        }
    }

    private void Show(string title, string message, string tag, bool isError)
    {
        if (_isRegistered)
        {
            try
            {
                var notification = new AppNotificationBuilder().AddText(title).AddText(message).BuildNotification();

                // Replaces the previous notification about the same rule.
                notification.Tag = tag;
                notification.ExpiresOnReboot = true;
                AppNotificationManager.Default.Show(notification);
                return;
            }
            catch (Exception ex)
            {
                LogShowFailed(ex);
            }
        }

        _tray.Notify(title, message, isError);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Registered for Windows notifications")]
    private partial void LogRegistered();

    [LoggerMessage(Level = LogLevel.Information, Message = "Windows notifications are not available in this process; the tray icon is used instead")]
    private partial void LogNotSupported();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Registering for Windows notifications failed; the tray icon is used instead")]
    private partial void LogRegisterFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Showing a notification failed")]
    private partial void LogShowFailed(Exception exception);
}
