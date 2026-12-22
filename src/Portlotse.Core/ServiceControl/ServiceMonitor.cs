using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Threading;

namespace Portlotse.Core.ServiceControl;

/// <summary>
/// Notices when the usbipd service is stopped or started while Portlotse runs. Polls the service control manager,
/// which is cheap (no process is started).
/// </summary>
public sealed partial class ServiceMonitor : IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(3);

    private readonly IServiceController _services;
    private readonly ILogger<ServiceMonitor> _logger;
    private readonly RefreshLoop _loop;
    private volatile object? _isRunning;

    public ServiceMonitor(IServiceController services, TimeProvider timeProvider, ILogger<ServiceMonitor>? logger = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _logger = logger ?? NullLogger<ServiceMonitor>.Instance;
        _loop = new RefreshLoop(RefreshAsync, timeProvider) { Interval = PollInterval };
    }

    /// <summary>Raised on a background thread when <see cref="IsRunning"/> changed, including the first result.</summary>
    public event EventHandler? IsRunningChanged;

    /// <summary>
    /// Whether the service runs; <c>null</c> until known. Starting, stopping and unreadable states keep the last value.
    /// </summary>
    public bool? IsRunning => (bool?)_isRunning;

    /// <summary>Suspends polling (window minimized or closed).</summary>
    public bool IsPaused
    {
        get => _loop.IsPaused;
        set => _loop.IsPaused = value;
    }

    /// <summary>Starts polling. Idempotent.</summary>
    public void Start() => _loop.Start();

    /// <inheritdoc />
    public void Dispose() => _loop.Dispose();

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var state = await _services.GetStateAsync(PrerequisiteReport.UsbipdServiceName, cancellationToken).ConfigureAwait(false);
            bool? isRunning = state switch
            {
                ServiceState.Running => true,
                ServiceState.Stopped or ServiceState.Paused or ServiceState.NotInstalled => false,
                _ => IsRunning,
            };
            if (isRunning != IsRunning)
            {
                _isRunning = isRunning;
                LogChanged(state);
                IsRunningChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "usbipd service: {State}")]
    private partial void LogChanged(ServiceState state);

    [LoggerMessage(Level = LogLevel.Error, Message = "Checking the usbipd service failed")]
    private partial void LogFailed(Exception exception);
}
