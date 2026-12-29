using H.NotifyIcon.Core;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;
using Portlotse.Windows.Shell;

namespace Portlotse.App.Services;

/// <summary>
/// Tray icon with a native menu: attached devices (click to detach), recently connected ones (click to attach), open, pause
/// auto-attach, exit. Uses no XAML, so it works without a window; only the confirmation for input devices opens it. Must be
/// used on the UI thread, whose message loop also serves the icon.
/// </summary>
public sealed partial class TrayService : IDisposable
{
    /// <summary>So many devices are offered to attach.</summary>
    private const int MaximumAttachable = 5;

    private readonly DeviceStateService _devices;
    private readonly RecentDevices _recent;
    private readonly InputDeviceDetector _inputDevices;
    private readonly DialogService _dialogs;
    private readonly DeviceActionService _actions;
    private readonly DeviceMonitor _monitor;
    private readonly DeviceAliases _aliases;
    private readonly SettingsService _settings;
    private readonly ILocalizer _localizer;
    private readonly ILogger<TrayService> _logger;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly TrayIcon _icon;
    private TrayIconImage? _image;
    private bool _wanted;

    public TrayService(
        AppInfo appInfo,
        DeviceStateService devices,
        RecentDevices recent,
        InputDeviceDetector inputDevices,
        DialogService dialogs,
        DeviceActionService actions,
        DeviceMonitor monitor,
        DeviceAliases aliases,
        SettingsService settings,
        ILocalizer localizer,
        ILogger<TrayService> logger)
    {
        ArgumentNullException.ThrowIfNull(appInfo);
        _devices = devices;
        _recent = recent;
        _inputDevices = inputDevices;
        _dialogs = dialogs;
        _actions = actions;
        _monitor = monitor;
        _aliases = aliases;
        _settings = settings;
        _localizer = localizer;
        _logger = logger;

        // Windows ties the ID of the icon to the path of the program; the demo runs next to the real app.
        _icon = new TrayIcon(TrayIcon.CreateUniqueGuidForProcessPath(appInfo.IsDemo ? "demo" : null))
        {
            ToolTip = localizer.GetString("AppDisplayName"),
        };

        // With icon version 4, these cover mouse, touch and keyboard.
        _icon.MessageWindow.KeyboardEventReceived += OnIconEvent;

        // Explorer was (re)started, or the scale changed.
        _icon.MessageWindow.TaskbarCreated += OnTaskbarChanged;
        _icon.MessageWindow.DpiChanged += OnTaskbarChanged;
    }

    public event EventHandler? OpenRequested;

    public event EventHandler? ExitRequested;

    /// <summary>The icon is shown, so the app can be reached without a window.</summary>
    public bool IsVisible => _icon.IsCreated;

    /// <summary>Shows the icon. If the taskbar does not exist yet (autostart), it follows as soon as it does.</summary>
    public void Show()
    {
        _wanted = true;
        try
        {
            var image = TrayIconImage.Load(AppPaths.IconFile);
            _icon.UpdateIcon(image.Handle);
            _image?.Dispose();
            _image = image;
            _icon.Create();
            LogShown();
        }
        catch (Exception ex)
        {
            LogShowFailed(ex);
        }
    }

    public void Hide()
    {
        _wanted = false;
        _icon.TryRemove();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _shutdown.Cancel();
        _shutdown.Dispose();
        Hide();
        _icon.Dispose();
        _image?.Dispose();
    }

    private void OnTaskbarChanged(object? sender, EventArgs e)
    {
        if (_wanted)
        {
            _icon.TryRemove();
            Show();
        }
    }

    private void OnIconEvent(object? sender, MessageWindow.KeyboardEventReceivedEventArgs e)
    {
        // Not inside the window procedure of the icon: opening a window there would nest message handling.
        _dispatcher.TryEnqueue(() =>
        {
            try
            {
                if (e.KeyboardEvent == KeyboardEvent.ContextMenu)
                {
                    ShowMenu(e.Point.X, e.Point.Y);
                }
                else
                {
                    OpenRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch (Exception ex)
            {
                LogEventFailed(ex);
            }
        });
    }

    private void ShowMenu(int x, int y)
    {
        var menu = new PopupMenu();
        void Add(string text, Action? click, bool isChecked = false)
        {
            // "&" would underline the next character.
            var item = new PopupMenuItem(text.Replace("&", "&&", StringComparison.Ordinal), (_, _) => click?.Invoke())
            {
                Enabled = click is not null,
                Checked = isChecked,
            };
            menu.Items.Add(item);
        }

        var attached = _devices.Devices.Where(d => d.IsAttached).ToList();
        foreach (var device in attached)
        {
            Add(_localizer.Format("Device_DetachName", _aliases.NameOf(device)), () => _ = DetachAsync(device));
        }

        if (attached.Count == 0)
        {
            Add(_localizer.GetString("Tray_NothingAttached"), click: null);
        }

        menu.Items.Add(new PopupMenuSeparator());
        var attachable = _recent.GetAttachable(MaximumAttachable);
        foreach (var device in attachable)
        {
            Add(_localizer.Format("Device_AttachName", _aliases.NameOf(device)), () => _ = AttachAsync(device));
        }

        if (attachable.Count > 0)
        {
            menu.Items.Add(new PopupMenuSeparator());
        }

        Add(_localizer.GetString("Tray_Open"), () => OpenRequested?.Invoke(this, EventArgs.Empty));
        var isPaused = _settings.Current.AutoAttachPaused;
        Add(_localizer.GetString("Tray_PauseAutoAttach"), () => _settings.Update(s => s with { AutoAttachPaused = !isPaused }), isPaused);
        menu.Items.Add(new PopupMenuSeparator());
        Add(_localizer.GetString("Tray_Exit"), () => ExitRequested?.Invoke(this, EventArgs.Empty));

        // Otherwise the menu would stay open when the user clicks elsewhere.
        NativeWindow.BringToFront(_icon.WindowHandle);
        menu.Show(_icon.WindowHandle, x, y);
    }

    private Task DetachAsync(UsbDevice device) =>
        RunAsync(device, token => _actions.DetachAsync(device.InstanceId, unbind: false, token));

    private Task AttachAsync(UsbDevice device) => RunAsync(device, async token =>
    {
        if (await _inputDevices.IsInputDeviceOrHubAsync(device, token))
        {
            OpenRequested?.Invoke(this, EventArgs.Empty);
            if (!await _dialogs.ConfirmAsync(
                "Confirm_InputDeviceTitle", "Confirm_InputDeviceMessage", "Confirm_Attach", _aliases.NameOf(device)))
            {
                return;
            }
        }

        await _actions.AttachAsync(device.InstanceId, token);
    });

    /// <summary>Never throws; a failure is shown as a notification.</summary>
    private async Task RunAsync(UsbDevice device, Func<CancellationToken, Task> action)
    {
        try
        {
            var token = _shutdown.Token;
            try
            {
                await action(token);
            }
            finally
            {
                await _monitor.RefreshAsync(token);
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            LogActionFailed(ex, device.InstanceId);
            Notify(
                _localizer.Format("Devices_ActionFailedTitle", _aliases.NameOf(device)),
                ex is UsbipdException usbipd ? _localizer.Describe(usbipd.Error) : ex.Message,
                isError: true);
        }
    }

    /// <summary>Shows a message at the icon. Never throws.</summary>
    public void Notify(string title, string message, bool isError)
    {
        try
        {
            _icon.ShowNotification(title, message, isError ? NotificationIcon.Error : NotificationIcon.Info);
        }
        catch (Exception ex)
        {
            LogEventFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Tray icon shown")]
    private partial void LogShown();

    [LoggerMessage(Level = LogLevel.Warning, Message = "The tray icon could not be shown")]
    private partial void LogShowFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling a tray icon event failed")]
    private partial void LogEventFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "The tray menu action for {InstanceId} failed")]
    private partial void LogActionFailed(Exception exception, string instanceId);
}
