using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Threading;

namespace Portlotse.Core.Devices;

/// <summary>
/// Keeps <see cref="DeviceStateService"/> up to date: reads the state (debounced) when Windows reports a USB device
/// change, plus periodically as a fallback (e.g. for changes made with the usbipd command line).
/// </summary>
public sealed partial class DeviceMonitor : IDisposable
{
    /// <summary>Default fallback polling interval.</summary>
    public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromSeconds(5);

    private readonly DeviceStateService _state;
    private readonly IDeviceChangeSource _source;
    private readonly ILogger<DeviceMonitor> _logger;
    private readonly RefreshLoop _loop;
    private Exception? _lastError;

    public DeviceMonitor(DeviceStateService state, IDeviceChangeSource source, TimeProvider timeProvider, ILogger<DeviceMonitor>? logger = null)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _logger = logger ?? NullLogger<DeviceMonitor>.Instance;
        _loop = new RefreshLoop(RefreshAsync, timeProvider) { Interval = DefaultPollInterval };
        _source.Changed += OnSourceChanged;
    }

    /// <summary>
    /// Raised on a background thread when reading starts to fail, fails differently, or works again
    /// (not on every failed poll).
    /// </summary>
    public event EventHandler? LastErrorChanged;

    /// <summary>Why the last read failed, or <c>null</c> if it succeeded.</summary>
    public Exception? LastError => Volatile.Read(ref _lastError);

    /// <summary>Time between two reads of the fallback polling.</summary>
    public TimeSpan PollInterval
    {
        get => _loop.Interval;
        set => _loop.Interval = value;
    }

    /// <summary>Suspends the fallback polling (window minimized or closed). Device changes still lead to a refresh.</summary>
    public bool IsPollingPaused
    {
        get => _loop.IsPaused;
        set
        {
            if (_loop.IsPaused != value)
            {
                _loop.IsPaused = value;
                LogPaused(value);
            }
        }
    }

    /// <summary>Starts listening and polling. Idempotent.</summary>
    public void Start()
    {
        _source.Start();
        _loop.Start();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _source.Changed -= OnSourceChanged;
        _loop.Dispose();
    }

    private void OnSourceChanged(object? sender, EventArgs e) => _loop.Request();

    /// <summary>
    /// Reads the state now. Failures are reported in <see cref="LastError"/>; throws only
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        Exception? error = null;
        try
        {
            await _state.RefreshAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            // On shutdown, services disposed in the meantime cause arbitrary exceptions.
            cancellationToken.ThrowIfCancellationRequested();
            error = ex;
        }

        var previous = Interlocked.Exchange(ref _lastError, error);
        if (previous?.Message != error?.Message)
        {
            if (error is not null)
            {
                LogRefreshFailed(error);
            }

            LastErrorChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Device polling paused: {IsPaused}")]
    private partial void LogPaused(bool isPaused);

    [LoggerMessage(Level = LogLevel.Error, Message = "Reading the device list failed")]
    private partial void LogRefreshFailed(Exception exception);
}
