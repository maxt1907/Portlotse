using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Processes;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.Prerequisites;

/// <summary>
/// <see cref="IPrerequisiteChecker"/>: locates usbipd.exe, reads its version, checks the service and WSL.
/// </summary>
public sealed partial class PrerequisiteChecker : IPrerequisiteChecker
{
    private readonly UsbipdLocator _locator;
    private readonly IProcessRunner _processRunner;
    private readonly IServiceStatusSource _serviceStatus;
    private readonly IWslStatusService _wsl;
    private readonly IWingetInstaller _winget;
    private readonly ILogger<PrerequisiteChecker> _logger;

    public PrerequisiteChecker(
        UsbipdLocator locator,
        IProcessRunner processRunner,
        IServiceStatusSource serviceStatus,
        IWslStatusService wsl,
        IWingetInstaller winget,
        ILogger<PrerequisiteChecker>? logger = null)
    {
        _locator = locator ?? throw new ArgumentNullException(nameof(locator));
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _serviceStatus = serviceStatus ?? throw new ArgumentNullException(nameof(serviceStatus));
        _wsl = wsl ?? throw new ArgumentNullException(nameof(wsl));
        _winget = winget ?? throw new ArgumentNullException(nameof(winget));
        _logger = logger ?? NullLogger<PrerequisiteChecker>.Instance;
    }

    /// <summary>Timeout of <c>usbipd --version</c>.</summary>
    public TimeSpan VersionTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <inheritdoc />
    public async Task<PrerequisiteReport> CheckAsync(CancellationToken cancellationToken)
    {
        // Independent checks run in parallel; the status is decided afterwards in priority order.
        var serviceTask = GetServiceStateAsync(cancellationToken);
        var wslTask = _wsl.GetStatusAsync(cancellationToken);

        var path = _locator.Locate();
        var version = path is null ? null : await GetVersionAsync(path, cancellationToken).ConfigureAwait(false);
        var serviceState = await serviceTask.ConfigureAwait(false);
        var wsl = await wslTask.ConfigureAwait(false);

        var status = Evaluate(path, version, serviceState, wsl);
        var winget = status is PrerequisiteStatus.UsbipdMissing or PrerequisiteStatus.UsbipdOutdated
            && await _winget.IsAvailableAsync(cancellationToken).ConfigureAwait(false);

        LogResult(status, path, version, serviceState, wsl.IsInstalled, wsl.InstalledDistributions.Count, wsl.RunningDistributions.Count);
        return new PrerequisiteReport
        {
            Status = status,
            UsbipdPath = path,
            UsbipdVersion = version,
            ServiceState = serviceState,
            Wsl = wsl,
            WingetAvailable = winget,
        };
    }

    /// <summary>Decides the overall status from the individual results.</summary>
    public static PrerequisiteStatus Evaluate(string? usbipdPath, Version? usbipdVersion, ServiceState serviceState, WslStatus wsl)
    {
        ArgumentNullException.ThrowIfNull(wsl);

        // A missing service means a broken or partial install: reinstalling is the fix.
        if (usbipdPath is null || serviceState == ServiceState.NotInstalled)
        {
            return PrerequisiteStatus.UsbipdMissing;
        }

        if (usbipdVersion is null || usbipdVersion < PrerequisiteReport.MinimumUsbipdVersion)
        {
            return PrerequisiteStatus.UsbipdOutdated;
        }

        // Unknown: the state could not be read (e.g. access problem); do not block the user on that.
        if (serviceState is not (ServiceState.Running or ServiceState.Unknown))
        {
            return PrerequisiteStatus.ServiceStopped;
        }

        return wsl.IsInstalled ? PrerequisiteStatus.Ok : PrerequisiteStatus.WslMissing;
    }

    private async Task<Version?> GetVersionAsync(string path, CancellationToken cancellationToken)
    {
        try
        {
            var result = await _processRunner.RunAsync(path, ["--version"], VersionTimeout, cancellationToken).ConfigureAwait(false);
            if (!result.TimedOut && result.ExitCode == 0 && UsbipdOutputParser.TryParseVersion(result.StdOut, out var version))
            {
                return version;
            }

            LogVersionUnreadable(path, result.ExitCode, result.TimedOut, result.StdOut.Trim());
            return null;
        }
        catch (ProcessStartException ex)
        {
            LogVersionStartFailed(ex, path);
            return null;
        }
    }

    private async Task<ServiceState> GetServiceStateAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await _serviceStatus.GetStateAsync(PrerequisiteReport.UsbipdServiceName, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            LogServiceStateFailed(ex);
            return ServiceState.Unknown;
        }
    }

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Prerequisites: {Status} (usbipd '{Path}', version {Version}, service {ServiceState}, WSL installed {WslInstalled}, {InstalledDistributions} installed and {RunningDistributions} running distributions)")]
    private partial void LogResult(PrerequisiteStatus status, string? path, Version? version, ServiceState serviceState, bool wslInstalled, int installedDistributions, int runningDistributions);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot read usbipd version from '{Path}' (exit code {ExitCode}, timed out {TimedOut}): {Output}")]
    private partial void LogVersionUnreadable(string path, int exitCode, bool timedOut, string output);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot start '{Path}'")]
    private partial void LogVersionStartFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot read the state of the usbipd service")]
    private partial void LogServiceStateFailed(Exception exception);
}
