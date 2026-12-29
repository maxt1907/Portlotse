using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Threading;

namespace Portlotse.Core.Wsl;

/// <summary>
/// Watches the WSL status by polling: there is no notification for a starting or stopping distribution.
/// Polls less often than the device list, because a check starts up to four <c>wsl.exe</c> processes.
/// </summary>
public sealed partial class WslStatusMonitor : IDisposable
{
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(15);

    private readonly IWslStatusService _service;
    private readonly ILogger<WslStatusMonitor> _logger;
    private readonly RefreshLoop _loop;
    private WslStatus? _status;

    public WslStatusMonitor(IWslStatusService service, TimeProvider timeProvider, ILogger<WslStatusMonitor>? logger = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _logger = logger ?? NullLogger<WslStatusMonitor>.Instance;
        _loop = new RefreshLoop(RefreshAsync, timeProvider) { Interval = PollInterval };
    }

    /// <summary>Raised on a background thread when <see cref="Status"/> changed.</summary>
    public event EventHandler? StatusChanged;

    /// <summary>Latest status; <c>null</c> until the first check finished.</summary>
    public WslStatus? Status => Volatile.Read(ref _status);

    /// <summary>Suspends polling (nobody needs the result).</summary>
    public bool IsPaused
    {
        get => _loop.IsPaused;
        set => _loop.IsPaused = value;
    }

    /// <summary>Starts polling. Idempotent.</summary>
    public void Start() => _loop.Start();

    /// <summary>Requests a check soon.</summary>
    public void Request() => _loop.Request();

    /// <inheritdoc />
    public void Dispose() => _loop.Dispose();

    /// <summary>Checks now and updates <see cref="Status"/>. Failures are logged; throws only <see cref="OperationCanceledException"/>.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            var status = await _service.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            var previous = Interlocked.Exchange(ref _status, status);
            if (previous is null || !IsSame(previous, status))
            {
                LogChanged(status.IsInstalled, status.InstalledDistributions.Count, status.RunningDistributions.Count);
                StatusChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (Exception ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LogFailed(ex);
        }
    }

    // The record compares its lists by reference.
    private static bool IsSame(WslStatus a, WslStatus b) =>
        a.IsInstalled == b.IsInstalled
        && a.InstalledDistributions.SequenceEqual(b.InstalledDistributions)
        && a.RunningDistributions.SequenceEqual(b.RunningDistributions);

    [LoggerMessage(Level = LogLevel.Information, Message = "WSL status: installed {IsInstalled}, {Installed} distribution(s), {Running} running")]
    private partial void LogChanged(bool isInstalled, int installed, int running);

    [LoggerMessage(Level = LogLevel.Error, Message = "Checking WSL failed")]
    private partial void LogFailed(Exception exception);
}
