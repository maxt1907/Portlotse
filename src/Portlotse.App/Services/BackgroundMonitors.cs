using System.ComponentModel;
using Microsoft.UI.Dispatching;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;

namespace Portlotse.App.Services;

/// <summary>
/// Starts the monitors and auto-attach, which run with or without a window, and pauses polling while nobody needs the
/// result.
/// Used on the UI thread only.
/// </summary>
public sealed class BackgroundMonitors : IDisposable
{
    private readonly PrerequisiteMonitor _prerequisites;
    private readonly DeviceMonitor _devices;
    private readonly WslStatusMonitor _wsl;
    private readonly ServiceMonitor _service;
    private readonly AutoAttachService _autoAttach;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private bool _isDisposed;

    public BackgroundMonitors(
        PrerequisiteMonitor prerequisites,
        DeviceMonitor devices,
        WslStatusMonitor wsl,
        ServiceMonitor service,
        AutoAttachService autoAttach,
        SettingsService settings)
    {
        _prerequisites = prerequisites;
        _devices = devices;
        _wsl = wsl;
        _service = service;
        _autoAttach = autoAttach;
        _settings = settings;
        _prerequisites.PropertyChanged += OnPrerequisitesChanged;
        _settings.Changed += OnSettingsChanged;
        _autoAttach.StateChanged += OnAutoAttachChanged;
        _autoAttach.Notified += OnAutoAttachNotified;
        ApplyPollInterval();
        UpdatePaused();
    }

    /// <summary>The window is neither hidden in the tray nor minimized. Becoming visible refreshes everything right away.</summary>
    public bool IsWindowVisible
    {
        get;
        set
        {
            field = value;
            UpdatePaused();
        }
    }

    public void Start()
    {
        _ = _prerequisites.CheckAsync();
        _service.Start();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _prerequisites.PropertyChanged -= OnPrerequisitesChanged;
        _settings.Changed -= OnSettingsChanged;
        _autoAttach.StateChanged -= OnAutoAttachChanged;
        _autoAttach.Notified -= OnAutoAttachNotified;
        _isDisposed = true;
    }

    private void OnPrerequisitesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PrerequisiteMonitor.IsReady))
        {
            return;
        }

        if (_prerequisites.IsReady)
        {
            // Not earlier: the check determines the path of usbipd.
            _devices.Start();
            _wsl.Start();
            _autoAttach.Start();
        }

        _autoAttach.IsReady = _prerequisites.IsReady;
        UpdatePaused();
    }

    private void OnSettingsChanged(object? sender, EventArgs e) => Enqueue(() =>
    {
        ApplyPollInterval();
        UpdatePaused();
    });

    private void OnAutoAttachChanged(object? sender, EventArgs e) => Enqueue(UpdatePaused);

    private void OnAutoAttachNotified(object? sender, AutoAttachNotice e)
    {
        if (e.Error?.Kind == UsbipdErrorKind.ServiceNotRunning)
        {
            // Notices that usbipd is not ready; the rules go on once the service runs again.
            Enqueue(() => _ = _prerequisites.CheckAsync());
        }
    }

    private void Enqueue(Action action) => _dispatcher.TryEnqueue(() =>
    {
        if (!_isDisposed)
        {
            action();
        }
    });

    private void ApplyPollInterval() => _devices.PollInterval = TimeSpan.FromSeconds(_settings.Current.PollingIntervalSeconds);

    private void UpdatePaused()
    {
        // Device changes still arrive as events. The service may start after Portlotse when Windows starts, so it is
        // watched until everything is ready.
        _devices.IsPollingPaused = !IsWindowVisible && !_autoAttach.IsActive;
        _wsl.IsPaused = !IsWindowVisible && !_autoAttach.IsWaitingForWsl;
        _service.IsPaused = !IsWindowVisible && _prerequisites.IsReady;
    }
}
