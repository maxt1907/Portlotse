using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Platform;
using Portlotse.Core.Processes;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Wsl;

/// <summary>Starts WSL before a device is attached, or because the user asked for it.</summary>
public interface IWslStarter
{
    /// <summary>
    /// Does nothing unless <see cref="AppSettings.StartWslAutomatically"/> is set and no WSL 2 distribution is running.
    /// </summary>
    /// <exception cref="UsbipdException">The distribution did not start.</exception>
    Task EnsureRunningAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Starts the default distribution, whatever the setting is. Does nothing if a WSL 2 distribution is running or none
    /// is installed.
    /// </summary>
    /// <exception cref="UsbipdException">The distribution did not start.</exception>
    Task StartAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Starts the default distribution by running <c>cat</c> in it. WSL stops an idle distribution, which would detach the
/// device; <c>cat</c> keeps it running until its input is closed, at the latest when Portlotse ends.
/// </summary>
public sealed partial class WslStarter : IWslStarter, IDisposable
{
    private readonly IWslStatusService _status;
    private readonly IHeldProcessStarter _processes;
    private readonly ISystemEnvironment _environment;
    private readonly SettingsService _settings;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<WslStarter> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _lock = new();
    private IHeldProcess? _process;
    private bool _disposed;

    public WslStarter(
        IWslStatusService status,
        IHeldProcessStarter processes,
        ISystemEnvironment environment,
        SettingsService settings,
        TimeProvider timeProvider,
        ILogger<WslStarter>? logger = null)
    {
        _status = status ?? throw new ArgumentNullException(nameof(status));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? NullLogger<WslStarter>.Instance;
    }

    /// <summary>How long a distribution may take to start.</summary>
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(60);

    /// <summary>Time between two checks while it starts.</summary>
    public TimeSpan PollInterval { get; init; } = TimeSpan.FromSeconds(1);

    /// <inheritdoc />
    public Task EnsureRunningAsync(CancellationToken cancellationToken) =>
        _settings.Current.StartWslAutomatically ? StartAsync(cancellationToken) : Task.CompletedTask;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var status = await _status.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            if (status.IsDistributionRunning || !status.IsDistributionInstalled)
            {
                // Without a distribution, usbipd reports a precise error itself.
                return;
            }

            LogStarting();
            var process = Start();
            var start = _timeProvider.GetTimestamp();
            while (true)
            {
                await Task.Delay(PollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
                status = await _status.GetStatusAsync(cancellationToken).ConfigureAwait(false);
                if (status.IsDistributionRunning)
                {
                    LogStarted();
                    return;
                }

                if (process.HasExited)
                {
                    throw Failed("The default WSL distribution stopped right after starting.");
                }

                if (_timeProvider.GetElapsedTime(start) >= StartTimeout)
                {
                    throw Failed("No WSL 2 distribution is running after starting the default distribution.");
                }
            }
        }
        catch (Exception)
        {
            Stop();
            throw;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        Stop();
    }

    private IHeldProcess Start()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _process?.Dispose();
            _process = null;
            try
            {
                return _process = _processes.Start(WindowsPath.System32(_environment, "wsl.exe"), ["--exec", "cat"]);
            }
            catch (ProcessStartException ex)
            {
                throw Failed(ex.Message, ex);
            }
        }
    }

    private void Stop()
    {
        lock (_lock)
        {
            _process?.Dispose();
            _process = null;
        }
    }

    private UsbipdException Failed(string message, Exception? inner = null)
    {
        LogFailed(inner, message);
        return new UsbipdException(new UsbipdError(UsbipdErrorKind.WslStartFailed, message, -1, string.Empty), inner);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Starting the default WSL distribution")]
    private partial void LogStarting();

    [LoggerMessage(Level = LogLevel.Information, Message = "The default WSL distribution is running")]
    private partial void LogStarted();

    [LoggerMessage(Level = LogLevel.Error, Message = "Starting WSL failed: {Reason}")]
    private partial void LogFailed(Exception? exception, string reason);
}
