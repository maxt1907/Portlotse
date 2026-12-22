using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Usbipd;

namespace Portlotse.App.Services;

/// <summary>
/// Holds the latest prerequisite report and runs checks (one at a time). Used on the UI thread only.
/// Checks again when the usbipd service is stopped or started. After a successful check the resolved usbipd path is used for all further usbipd calls.
/// </summary>
public sealed partial class PrerequisiteMonitor : ObservableObject, IDisposable
{
    private readonly IPrerequisiteChecker _checker;
    private readonly UsbipdClientOptions _usbipdOptions;
    private readonly ServiceMonitor _service;
    private readonly ILogger<PrerequisiteMonitor> _logger;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly CancellationTokenSource _shutdown = new();
    private Task? _running;

    public PrerequisiteMonitor(
        IPrerequisiteChecker checker,
        UsbipdClientOptions usbipdOptions,
        ServiceMonitor service,
        ILogger<PrerequisiteMonitor> logger)
    {
        _checker = checker;
        _usbipdOptions = usbipdOptions;
        _service = service;
        _logger = logger;
        _service.IsRunningChanged += OnServiceChanged;
    }

    /// <summary>Latest report; <c>null</c> before the first check finished (or if it failed).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReady))]
    public partial PrerequisiteReport? Report { get; private set; }

    [ObservableProperty]
    public partial bool IsChecking { get; private set; }

    /// <summary>Message of an unexpected failure of the last check, or <c>null</c>.</summary>
    [ObservableProperty]
    public partial string? LastError { get; private set; }

    /// <summary>Everything is in place; the device list can be shown.</summary>
    public bool IsReady => Report?.IsOk == true;

    /// <summary>When the last check finished.</summary>
    public DateTimeOffset LastCheck { get; private set; } = DateTimeOffset.MinValue;

    /// <summary>Runs a check, or returns the one already running.</summary>
    public Task CheckAsync()
    {
        if (_running is { IsCompleted: false })
        {
            return _running;
        }

        _running = RunCheckAsync();
        return _running;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _service.IsRunningChanged -= OnServiceChanged;
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private void OnServiceChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(() => _ = CheckServiceChangeAsync());

    /// <summary>Checks again if the report no longer matches the state of the service.</summary>
    private async Task CheckServiceChangeAsync()
    {
        // A running check may have read the old state. RunCheckAsync never throws.
        if (_running is { IsCompleted: false } running)
        {
            await running;
        }

        if (!_shutdown.IsCancellationRequested
            && _service.IsRunning is { } isRunning
            && (Report?.ServiceState == ServiceState.Running) != isRunning)
        {
            await CheckAsync();
        }
    }

    private async Task RunCheckAsync()
    {
        IsChecking = true;
        try
        {
            var report = await _checker.CheckAsync(_shutdown.Token);
            if (report.UsbipdPath is not null)
            {
                _usbipdOptions.ExecutablePath = report.UsbipdPath;
            }

            LastError = null;
            Report = report;
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        catch (Exception ex)
        {
            LogCheckFailed(ex);
            LastError = ex.Message;
            Report = null;
        }
        finally
        {
            LastCheck = DateTimeOffset.UtcNow;
            IsChecking = false;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Prerequisite check failed")]
    private partial void LogCheckFailed(Exception exception);
}
