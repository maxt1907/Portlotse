using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Platform;
using Portlotse.Core.Processes;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// <see cref="IUsbipdClient"/> that invokes the usbipd CLI through <see cref="IProcessRunner"/>
/// (non-elevated commands) and <see cref="IElevatedRunner"/> (bind/unbind).
/// </summary>
public sealed partial class UsbipdClient : IUsbipdClient, IDisposable
{
    private readonly IProcessRunner _processRunner;
    private readonly IElevatedRunner _elevatedRunner;
    private readonly ISystemEnvironment _environment;
    private readonly UsbipdClientOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<UsbipdClient> _logger;
    private readonly OperationSerializer _mutations = new();

    public UsbipdClient(
        IProcessRunner processRunner,
        IElevatedRunner elevatedRunner,
        UsbipdClientOptions? options = null,
        TimeProvider? timeProvider = null,
        ISystemEnvironment? environment = null,
        ILogger<UsbipdClient>? logger = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _elevatedRunner = elevatedRunner ?? throw new ArgumentNullException(nameof(elevatedRunner));
        _environment = environment ?? new SystemEnvironment();
        _options = options ?? new UsbipdClientOptions();
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<UsbipdClient>.Instance;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UsbDevice>> GetStateAsync(CancellationToken cancellationToken)
    {
        var result = await RunAsync(["state"], _options.StateTimeout, cancellationToken).ConfigureAwait(false);
        ThrowIfFailed("state", result);
        return UsbipdOutputParser.ParseState(result.StdOut);
    }

    /// <inheritdoc />
    public async Task<Version> GetVersionAsync(CancellationToken cancellationToken)
    {
        var result = await RunAsync(["--version"], _options.VersionTimeout, cancellationToken).ConfigureAwait(false);
        ThrowIfFailed("--version", result);
        if (!UsbipdOutputParser.TryParseVersion(result.StdOut, out var version))
        {
            throw new UsbipdException(new UsbipdError(
                UsbipdErrorKind.InvalidOutput,
                $"Cannot parse usbipd version from '{result.StdOut.Trim()}'.",
                result.ExitCode,
                result.StdOut));
        }

        return version;
    }

    /// <inheritdoc />
    public Task AttachAsync(string busId, CancellationToken cancellationToken)
    {
        BusId.ThrowIfInvalid(busId);

        // --busid before --wsl: --wsl takes an optional (deprecated) distribution argument.
        return _mutations.RunAsync(
            async ct =>
            {
                var result = await RunAsync(["attach", "--busid", busId, "--wsl"], _options.AttachTimeout, ct).ConfigureAwait(false);
                ThrowIfFailed("attach", result);
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task DetachAsync(string busId, CancellationToken cancellationToken)
    {
        BusId.ThrowIfInvalid(busId);

        return _mutations.RunAsync(
            async ct =>
            {
                var result = await RunAsync(["detach", "--busid", busId], _options.DetachTimeout, ct).ConfigureAwait(false);
                ThrowIfFailed("detach", result);

                // Known timing issue: re-attaching right after a detach can fail. Holding the queue until the
                // detach is visible in `usbipd state` keeps the next attach of this bus ID from racing it.
                await WaitUntilDetachedAsync(busId, ct).ConfigureAwait(false);
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public Task BindAsync(string busId, bool force, CancellationToken cancellationToken)
    {
        BusId.ThrowIfInvalid(busId);
        string[] arguments = force ? ["bind", "--busid", busId, "--force"] : ["bind", "--busid", busId];
        return _mutations.RunAsync(ct => RunElevatedAsync("bind", arguments, ct), cancellationToken);
    }

    /// <inheritdoc />
    public Task UnbindAsync(string busId, CancellationToken cancellationToken)
    {
        BusId.ThrowIfInvalid(busId);
        return _mutations.RunAsync(ct => RunElevatedAsync("unbind", ["unbind", "--busid", busId], ct), cancellationToken);
    }

    /// <inheritdoc />
    public Task UnbindByGuidAsync(Guid persistedGuid, CancellationToken cancellationToken) =>
        _mutations.RunAsync(ct => RunElevatedAsync("unbind", ["unbind", "--guid", persistedGuid.ToString("D")], ct), cancellationToken);

    /// <inheritdoc />
    public Task UnbindByGuidsAsync(IReadOnlyList<Guid> persistedGuids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(persistedGuids);
        return _mutations.RunAsync(
            async ct =>
            {
                if (persistedGuids.Count > 1 && ElevatedBatch.IsSafePath(_options.ExecutablePath))
                {
                    var cmd = WindowsPath.System32(_environment, "cmd.exe");
                    foreach (var chunk in persistedGuids.Chunk(ElevatedBatch.MaximumCount))
                    {
                        var timeout = _options.BindTimeout + (_options.BatchTimeoutPerDevice * chunk.Length);
                        await RunElevatedAsync("unbind", cmd, ElevatedBatch.UnbindArguments(_options.ExecutablePath, chunk), timeout, ct).ConfigureAwait(false);
                    }

                    return;
                }

                foreach (var guid in persistedGuids)
                {
                    await RunElevatedAsync("unbind", ["unbind", "--guid", guid.ToString("D")], ct).ConfigureAwait(false);
                }
            },
            cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose() => _mutations.Dispose();

    private async Task<ProcessResult> RunAsync(string[] arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ProcessResult result;
        try
        {
            result = await _processRunner.RunAsync(_options.ExecutablePath, arguments, timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            throw NotFound(ex);
        }

        if (result.TimedOut)
        {
            LogTimeout(arguments[0], timeout);
            throw new UsbipdException(new UsbipdError(
                UsbipdErrorKind.Timeout,
                $"usbipd {arguments[0]} did not finish within {timeout.TotalSeconds:0} s.",
                result.ExitCode,
                result.StdErr));
        }

        return result;
    }

    private Task RunElevatedAsync(string command, string[] arguments, CancellationToken cancellationToken) =>
        RunElevatedAsync(command, _options.ExecutablePath, arguments, _options.BindTimeout, cancellationToken);

    private async Task RunElevatedAsync(string command, string fileName, string[] arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ElevatedProcessResult result;
        try
        {
            result = await _elevatedRunner.RunAsync(fileName, arguments, timeout, cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            throw NotFound(ex);
        }

        if (result.Declined)
        {
            throw new UsbipdException(new UsbipdError(UsbipdErrorKind.ElevationDeclined, "The elevation prompt was declined.", -1, string.Empty));
        }

        if (result.TimedOut)
        {
            LogTimeout(command, timeout);
            throw new UsbipdException(new UsbipdError(
                UsbipdErrorKind.Timeout,
                $"usbipd {command} did not finish within {timeout.TotalSeconds:0} s.",
                -1,
                string.Empty));
        }

        var error = UsbipdErrorParser.FromExitCode(result.ExitCode);
        if (error is not null)
        {
            LogFailed(command, error.ExitCode, error.Kind, error.Message);
            throw new UsbipdException(error);
        }
    }

    private void ThrowIfFailed(string command, ProcessResult result)
    {
        var error = UsbipdErrorParser.Parse(result.ExitCode, result.StdErr);
        if (error is null)
        {
            return;
        }

        if (error.Kind == UsbipdErrorKind.Unknown)
        {
            LogUnknownError(command, error.ExitCode, error.RawOutput);
        }
        else
        {
            LogFailed(command, error.ExitCode, error.Kind, error.Message);
        }

        throw new UsbipdException(error);
    }

    private async Task WaitUntilDetachedAsync(string busId, CancellationToken cancellationToken)
    {
        var deadline = _timeProvider.GetUtcNow() + _options.DetachSettleTimeout;
        while (true)
        {
            try
            {
                var devices = await GetStateAsync(cancellationToken).ConfigureAwait(false);
                var device = devices.FirstOrDefault(d => string.Equals(d.BusId, busId, StringComparison.Ordinal));
                if (device is null || !device.IsAttached)
                {
                    return;
                }
            }
            catch (UsbipdException ex)
            {
                // The detach itself succeeded; failing to confirm it must not turn into an error.
                LogDetachConfirmFailed(ex, busId);
                return;
            }

            if (_timeProvider.GetUtcNow() >= deadline)
            {
                LogDetachNotSettled(busId, _options.DetachSettleTimeout);
                return;
            }

            await Task.Delay(_options.DetachPollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private UsbipdException NotFound(ProcessStartException ex)
    {
        LogNotFound(ex, _options.ExecutablePath);
        return new UsbipdException(
            new UsbipdError(UsbipdErrorKind.ExecutableNotFound, ex.Message, -1, string.Empty),
            ex);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "usbipd {Command} timed out after {Timeout}")]
    private partial void LogTimeout(string command, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Warning, Message = "usbipd {Command} failed with exit code {ExitCode}: {Kind} ({Message})")]
    private partial void LogFailed(string command, int exitCode, UsbipdErrorKind kind, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "usbipd {Command} failed with unrecognized error, exit code {ExitCode}: {RawOutput}")]
    private partial void LogUnknownError(string command, int exitCode, string rawOutput);

    [LoggerMessage(Level = LogLevel.Error, Message = "usbipd could not be started from '{Path}'")]
    private partial void LogNotFound(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not confirm detach of {BusId}")]
    private partial void LogDetachConfirmFailed(Exception exception, string busId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device {BusId} still reported as attached {Timeout} after detach")]
    private partial void LogDetachNotSettled(string busId, TimeSpan timeout);
}
