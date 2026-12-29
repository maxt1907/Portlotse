using Portlotse.Core.Prerequisites;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.Demo;

/// <summary>
/// Shared state of the demo prerequisites: starts with a configurable status (see <c>--demo-status</c>);
/// the demo actions on the setup page fix it.
/// </summary>
public sealed class DemoPrerequisiteState
{
    private int _status;

    public DemoPrerequisiteState(PrerequisiteStatus initialStatus = PrerequisiteStatus.Ok)
    {
        _status = (int)initialStatus;
    }

    public PrerequisiteStatus Status
    {
        get => (PrerequisiteStatus)Volatile.Read(ref _status);
        set => Volatile.Write(ref _status, (int)value);
    }
}

/// <summary><see cref="IPrerequisiteChecker"/> for demo mode.</summary>
public sealed class DemoPrerequisiteChecker(DemoPrerequisiteState state) : IPrerequisiteChecker
{
    public const string DemoUsbipdPath = @"C:\Program Files\usbipd-win\usbipd.exe";

    /// <inheritdoc />
    public async Task<PrerequisiteReport> CheckAsync(CancellationToken cancellationToken)
    {
        // Short pause so the "checking" state is visible, like a real check.
        await Task.Delay(TimeSpan.FromMilliseconds(300), cancellationToken).ConfigureAwait(false);
        var status = state.Status;
        return new PrerequisiteReport
        {
            Status = status,
            UsbipdPath = status == PrerequisiteStatus.UsbipdMissing ? null : DemoUsbipdPath,
            UsbipdVersion = status switch
            {
                PrerequisiteStatus.UsbipdMissing => null,
                PrerequisiteStatus.UsbipdOutdated => new Version(4, 4, 0),
                _ => new Version(5, 3, 0),
            },
            ServiceState = status switch
            {
                PrerequisiteStatus.UsbipdMissing => ServiceState.NotInstalled,
                PrerequisiteStatus.ServiceStopped => ServiceState.Stopped,
                _ => ServiceState.Running,
            },
            Wsl = status == PrerequisiteStatus.WslMissing ? WslStatus.NotInstalled : DemoWsl.Running,
            WingetAvailable = true,
        };
    }
}

/// <summary><see cref="IServiceController"/> for demo mode: starting always succeeds.</summary>
public sealed class DemoServiceController(DemoPrerequisiteState state) : IServiceController
{
    /// <inheritdoc />
    public Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken) =>
        Task.FromResult(state.Status switch
        {
            PrerequisiteStatus.UsbipdMissing => ServiceState.NotInstalled,
            PrerequisiteStatus.ServiceStopped => ServiceState.Stopped,
            _ => ServiceState.Running,
        });

    /// <inheritdoc />
    public async Task<ServiceStartResult> StartAsync(string serviceName, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(800), cancellationToken).ConfigureAwait(false);
        if (state.Status == PrerequisiteStatus.ServiceStopped)
        {
            state.Status = PrerequisiteStatus.Ok;
        }

        return new ServiceStartResult(ServiceStartOutcome.Started, 0);
    }
}

/// <summary><see cref="IWingetInstaller"/> for demo mode: installing always succeeds.</summary>
public sealed class DemoWingetInstaller(DemoPrerequisiteState state) : IWingetInstaller
{
    /// <inheritdoc />
    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken) => Task.FromResult(true);

    /// <inheritdoc />
    public async Task<WingetResult> InstallUsbipdAsync(bool upgrade, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken).ConfigureAwait(false);
        if (state.Status is PrerequisiteStatus.UsbipdMissing or PrerequisiteStatus.UsbipdOutdated)
        {
            state.Status = PrerequisiteStatus.Ok;
        }

        return new WingetResult(0);
    }
}

/// <summary>
/// WSL in demo mode: two running distributions, or none until the user starts one (<c>--demo-wsl-stopped</c>).
/// </summary>
public sealed class DemoWsl(bool isStopped) : IWslStatusService, IWslStarter
{
    private volatile bool _isStopped = isStopped;

    internal static WslStatus Running { get; } = new(true, ["Ubuntu", "Debian"], ["Ubuntu", "Debian"]);

    /// <inheritdoc />
    public Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        Task.FromResult(_isStopped ? Running with { RunningDistributions = [] } : Running);

    /// <inheritdoc />
    public Task EnsureRunningAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <inheritdoc />
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(1.5), cancellationToken).ConfigureAwait(false);
        _isStopped = false;
    }
}
