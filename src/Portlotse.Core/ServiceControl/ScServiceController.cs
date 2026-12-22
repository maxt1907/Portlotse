using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Platform;
using Portlotse.Core.Processes;

namespace Portlotse.Core.ServiceControl;

/// <summary>
/// <see cref="IServiceController"/> that reads states through <see cref="IServiceStatusSource"/> and starts
/// services with an elevated <c>sc.exe start &lt;name&gt;</c>, then polls until the service runs.
/// </summary>
public sealed partial class ScServiceController : IServiceController
{
    /// <summary><c>sc.exe</c> exit code ERROR_SERVICE_ALREADY_RUNNING.</summary>
    public const int ErrorServiceAlreadyRunning = 1056;

    /// <summary><c>sc.exe</c> exit code ERROR_SERVICE_DOES_NOT_EXIST.</summary>
    public const int ErrorServiceDoesNotExist = 1060;

    private readonly IServiceStatusSource _statusSource;
    private readonly IElevatedRunner _elevatedRunner;
    private readonly ISystemEnvironment _environment;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<ScServiceController> _logger;

    public ScServiceController(
        IServiceStatusSource statusSource,
        IElevatedRunner elevatedRunner,
        ISystemEnvironment environment,
        TimeProvider? timeProvider = null,
        ILogger<ScServiceController>? logger = null)
    {
        _statusSource = statusSource ?? throw new ArgumentNullException(nameof(statusSource));
        _elevatedRunner = elevatedRunner ?? throw new ArgumentNullException(nameof(elevatedRunner));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<ScServiceController>.Instance;
    }

    /// <summary>Timeout of <c>sc.exe</c>, counted after the UAC prompt.</summary>
    public TimeSpan CommandTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>How long to wait for the service to report <see cref="ServiceState.Running"/>.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <summary>Interval between state reads while waiting.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <inheritdoc />
    public Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);
        return _statusSource.GetStateAsync(serviceName, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<ServiceStartResult> StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        var state = await _statusSource.GetStateAsync(serviceName, cancellationToken).ConfigureAwait(false);
        switch (state)
        {
            case ServiceState.Running:
                return new ServiceStartResult(ServiceStartOutcome.Started, 0);
            case ServiceState.NotInstalled:
                return new ServiceStartResult(ServiceStartOutcome.NotInstalled);
        }

        var sc = WindowsPath.System32(_environment, "sc.exe");
        ElevatedProcessResult result;
        try
        {
            result = await _elevatedRunner.RunAsync(sc, ["start", serviceName], CommandTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            LogStartFailed(ex, serviceName);
            return new ServiceStartResult(ServiceStartOutcome.Failed);
        }

        if (result.Declined)
        {
            return new ServiceStartResult(ServiceStartOutcome.Declined);
        }

        if (result.TimedOut)
        {
            return new ServiceStartResult(ServiceStartOutcome.TimedOut);
        }

        switch (result.ExitCode)
        {
            case 0 or ErrorServiceAlreadyRunning:
                break;
            case ErrorServiceDoesNotExist:
                return new ServiceStartResult(ServiceStartOutcome.NotInstalled, result.ExitCode);
            default:
                LogScFailed(serviceName, result.ExitCode);
                return new ServiceStartResult(ServiceStartOutcome.Failed, result.ExitCode);
        }

        var running = await WaitUntilRunningAsync(serviceName, cancellationToken).ConfigureAwait(false);
        return running
            ? new ServiceStartResult(ServiceStartOutcome.Started, result.ExitCode)
            : new ServiceStartResult(ServiceStartOutcome.TimedOut, result.ExitCode);
    }

    private async Task<bool> WaitUntilRunningAsync(string serviceName, CancellationToken cancellationToken)
    {
        var deadline = _timeProvider.GetUtcNow() + StartTimeout;
        while (true)
        {
            var state = await _statusSource.GetStateAsync(serviceName, cancellationToken).ConfigureAwait(false);
            if (state == ServiceState.Running)
            {
                return true;
            }

            if (state is ServiceState.NotInstalled || _timeProvider.GetUtcNow() >= deadline)
            {
                LogNotRunning(serviceName, state);
                return false;
            }

            await Task.Delay(PollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not start sc.exe for service {ServiceName}")]
    private partial void LogStartFailed(Exception exception, string serviceName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "sc.exe start {ServiceName} failed with exit code {ExitCode}")]
    private partial void LogScFailed(string serviceName, int exitCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Service {ServiceName} did not reach the running state (last state {State})")]
    private partial void LogNotRunning(string serviceName, ServiceState state);
}
