using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Threading;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.AutoAttach;

/// <summary>
/// Attaches the devices of the enabled rules when they are plugged in, when the app starts and when WSL starts. Works on
/// snapshots: every change of the devices, WSL or the settings leads to a pass over all rules, one attempt at a time.
/// </summary>
/// <remarks>
/// A device the user detached with Portlotse stays detached until it is plugged in again. A device lost for another
/// reason (reset, WSL stopped, <c>usbipd detach</c> in a terminal) is attached again, but that never starts WSL.
/// </remarks>
public sealed partial class AutoAttachService : IDisposable
{
    /// <summary>Pauses between attempts; when they are used up, the rule is paused.</summary>
    public static readonly IReadOnlyList<TimeSpan> RetryDelays =
        [TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(15)];

    /// <summary>Losing a device sooner than this after attaching it counts as a failure, so a loop ends as well.</summary>
    internal static readonly TimeSpan StableTime = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Detaching makes Windows recognize the device anew, which looks like plugging it in again. An absence only counts as
    /// real if it lasts longer than this or starts later than this after the user detached the device.
    /// </summary>
    internal static readonly TimeSpan ReconnectTime = TimeSpan.FromSeconds(5);

    /// <summary>
    /// The same for a device lost while attached, which happens when WSL is shut down. Longer, because starting WSL right
    /// after the user has stopped it would be worse than waiting for it.
    /// </summary>
    internal static readonly TimeSpan WslStartGap = TimeSpan.FromSeconds(15);

    /// <summary>How long an attached device may take to show up as attached.</summary>
    internal static readonly TimeSpan SettleTimeout = TimeSpan.FromSeconds(5);

    internal static readonly TimeSpan SettlePollInterval = TimeSpan.FromMilliseconds(500);

    private readonly SettingsService _settings;
    private readonly DeviceStateService _devices;
    private readonly DeviceActionService _actions;
    private readonly WslStatusMonitor _wsl;
    private readonly InputDeviceDetector _inputDevices;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AutoAttachService> _logger;
    private readonly AsyncSignal _signal;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly Lock _lock = new();
    private readonly Dictionary<Guid, RuleRuntime> _runtimes = [];
    private Dictionary<Guid, AutoAttachState> _states = [];
    private bool _isStarted;
    private bool _isDisposed;
    private bool _isReady;

    public AutoAttachService(
        SettingsService settings,
        DeviceStateService devices,
        DeviceActionService actions,
        WslStatusMonitor wsl,
        InputDeviceDetector inputDevices,
        TimeProvider timeProvider,
        ILogger<AutoAttachService>? logger = null)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _devices = devices ?? throw new ArgumentNullException(nameof(devices));
        _actions = actions ?? throw new ArgumentNullException(nameof(actions));
        _wsl = wsl ?? throw new ArgumentNullException(nameof(wsl));
        _inputDevices = inputDevices ?? throw new ArgumentNullException(nameof(inputDevices));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? NullLogger<AutoAttachService>.Instance;
        _signal = new AsyncSignal(timeProvider);

        _settings.Changed += OnChanged;
        _devices.DevicesChanged += OnDevicesChanged;
        _wsl.StatusChanged += OnChanged;
        _actions.ReleaseChanged += OnReleaseChanged;
    }

    /// <summary>Raised on a background thread when the state of a rule changed.</summary>
    public event EventHandler? StateChanged;

    /// <summary>Raised on a background thread.</summary>
    public event EventHandler<AutoAttachNotice>? Notified;

    /// <summary>usbipd can be used. Nothing is attached before; a stopped service is not held against the rules.</summary>
    public bool IsReady
    {
        get => Volatile.Read(ref _isReady);
        set
        {
            lock (_lock)
            {
                if (_isReady == value)
                {
                    return;
                }

                Volatile.Write(ref _isReady, value);
                foreach (var runtime in _runtimes.Values.Where(r => r.Error?.Kind == UsbipdErrorKind.ServiceNotRunning))
                {
                    runtime.ClearFailures();
                }
            }

            _signal.Set();
        }
    }

    /// <summary>There is an enabled rule and auto-attach is not paused.</summary>
    public bool IsActive => _settings.Current is { AutoAttachPaused: false } settings && settings.AutoAttachRules.Any(r => r.Enabled);

    /// <summary>A device waits for WSL to start, so the WSL status must be watched.</summary>
    public bool IsWaitingForWsl
    {
        get
        {
            lock (_lock)
            {
                return _states.Values.Any(s => s.Status == AutoAttachStatus.WaitingForWsl);
            }
        }
    }

    public AutoAttachState GetState(Guid ruleId)
    {
        lock (_lock)
        {
            return _states.GetValueOrDefault(ruleId) ?? new AutoAttachState(AutoAttachStatus.NotConnected);
        }
    }

    /// <summary>Starts working. Idempotent.</summary>
    public void Start()
    {
        lock (_lock)
        {
            if (_isStarted || _isDisposed)
            {
                return;
            }

            _isStarted = true;
        }

        var token = _shutdown.Token;
        _ = Task.Run(() => RunAsync(token), token);
    }

    /// <summary>Resumes a paused rule and tries again right away.</summary>
    public void Retry(Guid ruleId)
    {
        lock (_lock)
        {
            if (_runtimes.TryGetValue(ruleId, out var runtime))
            {
                runtime.ClearFailures();
                runtime.Release = ReleaseState.None;
                runtime.MayStartWsl = true;
            }
        }

        _signal.Set();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            if (_isDisposed)
            {
                return;
            }

            _isDisposed = true;
        }

        _settings.Changed -= OnChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
        _wsl.StatusChanged -= OnChanged;
        _actions.ReleaseChanged -= OnReleaseChanged;
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    private void OnChanged(object? sender, EventArgs e) => _signal.Set();

    private void OnDevicesChanged(object? sender, DeviceChangeSet e) => _signal.Set();

    private void OnReleaseChanged(object? sender, DeviceRelease e)
    {
        lock (_lock)
        {
            foreach (var runtime in _runtimes.Values.Where(r => DeviceDiff.KeyComparer.Equals(r.InstanceId, e.InstanceId)))
            {
                runtime.Release = e.IsReleased ? ReleaseState.Requested : ReleaseState.None;
            }
        }
    }

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                TimeSpan wait;
                try
                {
                    while (Evaluate(out wait) is { } due)
                    {
                        await AttemptAsync(due, cancellationToken).ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    // Must not end the loop; also not repeat a broken pass without a pause.
                    cancellationToken.ThrowIfCancellationRequested();
                    LogPassFailed(ex);
                    wait = RetryDelays[^1];
                }

                await _signal.WaitAsync(wait, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Disposed.
        }
    }

    /// <summary>
    /// Brings all rules in line with the current snapshot. Returns the first rule that must act now; if there is none,
    /// <paramref name="wait"/> is the time until the next retry.
    /// </summary>
    private Attempt? Evaluate(out TimeSpan wait)
    {
        wait = Timeout.InfiniteTimeSpan;
        Attempt? due = null;
        List<AutoAttachNotice> notices = [];
        bool isChanged;
        lock (_lock)
        {
            var settings = _settings.Current;
            var devices = _devices.Devices;
            var enabled = settings.AutoAttachRules.Where(r => r.Enabled).Select(r => r.Id).ToHashSet();
            foreach (var id in _runtimes.Keys.Where(id => !enabled.Contains(id)).ToList())
            {
                _runtimes.Remove(id);
            }

            var states = new Dictionary<Guid, AutoAttachState>();
            foreach (var rule in settings.AutoAttachRules)
            {
                if (!rule.Enabled)
                {
                    states[rule.Id] = new AutoAttachState(AutoAttachStatus.Disabled);
                    continue;
                }

                if (!_runtimes.TryGetValue(rule.Id, out var runtime))
                {
                    _runtimes.Add(rule.Id, runtime = new RuleRuntime());
                }

                var device = devices.FirstOrDefault(d => d.IsConnected && rule.Matches(d));
                if (runtime.Observe(device, _timeProvider))
                {
                    LogLost(rule.Id, device?.InstanceId ?? runtime.InstanceId);
                    Fail(rule, runtime, device, ConnectionLost, pause: false, notices);
                }

                states[rule.Id] = Describe(rule, runtime, device, settings, out var remaining);
                if (remaining == TimeSpan.Zero && due is null)
                {
                    due = new Attempt(rule, runtime, device!);
                    states[rule.Id] = new AutoAttachState(AutoAttachStatus.Attaching);
                }
                else if (remaining is { } time && (wait == Timeout.InfiniteTimeSpan || time < wait))
                {
                    wait = time;
                }
            }

            isChanged = states.Count != _states.Count || states.Any(s => _states.GetValueOrDefault(s.Key) != s.Value);
            _states = states;
        }

        if (isChanged)
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }

        Notify(notices);
        return due;
    }

    /// <param name="rule">The rule.</param>
    /// <param name="runtime">Its runtime.</param>
    /// <param name="device">Its device, if connected.</param>
    /// <param name="settings">Current settings.</param>
    /// <param name="remaining">Time until the next attempt, zero for now; <c>null</c> if none is planned.</param>
    private AutoAttachState Describe(AutoAttachRule rule, RuleRuntime runtime, UsbDevice? device, AppSettings settings, out TimeSpan? remaining)
    {
        remaining = null;
        if (runtime.IsPaused)
        {
            return new AutoAttachState(AutoAttachStatus.Paused, runtime.Error);
        }

        switch (device)
        {
            case null:
                return new AutoAttachState(AutoAttachStatus.NotConnected);
            case { IsAttached: true }:
                return new AutoAttachState(AutoAttachStatus.Attached);
            case { HasUsableBusId: false }:
                return new AutoAttachState(AutoAttachStatus.IncompatibleHub);
        }

        if (runtime.Release != ReleaseState.None)
        {
            return new AutoAttachState(AutoAttachStatus.Released);
        }

        if (!_isReady || settings.AutoAttachPaused)
        {
            return new AutoAttachState(AutoAttachStatus.Inactive);
        }

        if (runtime.NeedsConfirmation && !rule.AllowInputDevice)
        {
            return new AutoAttachState(AutoAttachStatus.NeedsConfirmation);
        }

        if (runtime.IsWaitingForWsl
            && _wsl.Status is not { IsDistributionRunning: true }
            && !(runtime.MayStartWsl && settings.StartWslAutomatically))
        {
            return new AutoAttachState(AutoAttachStatus.WaitingForWsl);
        }

        remaining = runtime.GetRemainingDelay(_timeProvider);
        return new AutoAttachState(AutoAttachStatus.Retrying, runtime.Error);
    }

    private async Task AttemptAsync(Attempt attempt, CancellationToken cancellationToken)
    {
        var (rule, runtime, device) = attempt;
        UsbipdError error;
        try
        {
            // The device class may only be known after the rule was created.
            if (!rule.AllowInputDevice && await _inputDevices.IsInputDeviceOrHubAsync(device, cancellationToken).ConfigureAwait(false))
            {
                LogNeedsConfirmation(rule.Id, device.InstanceId);
                lock (_lock)
                {
                    runtime.NeedsConfirmation = true;
                }

                return;
            }

            var isRunning = await IsWslRunningAsync(cancellationToken).ConfigureAwait(false);
            if (!isRunning && !(runtime.MayStartWsl && _settings.Current.StartWslAutomatically))
            {
                WaitForWsl(attempt);
                return;
            }

            LogAttaching(rule.Id, device.InstanceId);
            await _actions.AttachAsync(device.InstanceId, startWsl: !isRunning, cancellationToken).ConfigureAwait(false);
            if (await WaitUntilAttachedAsync(attempt, cancellationToken).ConfigureAwait(false))
            {
                LogAttached(rule.Id, device.InstanceId);
                lock (_lock)
                {
                    runtime.SetAttached(_timeProvider);
                }

                Notify([new AutoAttachNotice(AutoAttachNoticeKind.Attached, rule, device)]);
                return;
            }

            error = new UsbipdError(UsbipdErrorKind.AttachFailed, "The device does not show up as attached.", -1, string.Empty);
        }
        catch (UsbipdException ex)
        {
            error = ex.Error;
        }
        catch (Exception ex)
        {
            cancellationToken.ThrowIfCancellationRequested();
            LogAttemptFailed(ex, rule.Id);
            error = new UsbipdError(UsbipdErrorKind.Unknown, ex.Message, -1, string.Empty);
        }

        await HandleFailureAsync(attempt, error, cancellationToken).ConfigureAwait(false);
    }

    private async Task HandleFailureAsync(Attempt attempt, UsbipdError error, CancellationToken cancellationToken)
    {
        if (error.Kind == UsbipdErrorKind.WslNotRunning && !await IsWslRunningAsync(cancellationToken).ConfigureAwait(false))
        {
            WaitForWsl(attempt);
            return;
        }

        var isRefreshed = await TryRefreshAsync(cancellationToken).ConfigureAwait(false);
        var device = _devices.Find(attempt.Device.InstanceId);

        // Every further attempt to share the device would show another administrator prompt.
        var isSharingFailed = isRefreshed && device is { IsConnected: true, IsBound: false };
        List<AutoAttachNotice> notices = [];
        lock (_lock)
        {
            // Unplugged or taken back by the user in the meantime: nobody is to blame.
            var isGone = isRefreshed && device is not { IsConnected: true };
            if (!isGone && attempt.Runtime.Release == ReleaseState.None)
            {
                Fail(attempt.Rule, attempt.Runtime, device, error, isSharingFailed || error.Kind == UsbipdErrorKind.ElevationDeclined, notices);
            }
        }

        Notify(notices);
    }

    /// <summary>Counts a failure. Call with the lock held; <paramref name="notices"/> are sent without it.</summary>
    private void Fail(AutoAttachRule rule, RuleRuntime runtime, UsbDevice? device, UsbipdError error, bool pause, List<AutoAttachNotice> notices)
    {
        if (runtime.IsPaused)
        {
            return;
        }

        runtime.Error = error;
        if (pause || runtime.Failures >= RetryDelays.Count)
        {
            runtime.IsPaused = true;
            LogPaused(rule.Id, error.Kind, error.Message);
            notices.Add(new AutoAttachNotice(AutoAttachNoticeKind.Paused, rule, device, error));
            return;
        }

        var delay = RetryDelays[runtime.Failures++];
        runtime.SetDelay(delay, _timeProvider);
        LogRetry(rule.Id, delay, error.Kind, error.Message);
    }

    private void WaitForWsl(Attempt attempt)
    {
        LogWaitingForWsl(attempt.Rule.Id);
        lock (_lock)
        {
            attempt.Runtime.ClearFailures();
            attempt.Runtime.IsWaitingForWsl = true;
        }
    }

    /// <summary>Via the monitor, so that WSL starting later is noticed as a change.</summary>
    private async Task<bool> IsWslRunningAsync(CancellationToken cancellationToken)
    {
        await _wsl.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return _wsl.Status is { IsDistributionRunning: true };
    }

    private async Task<bool> WaitUntilAttachedAsync(Attempt attempt, CancellationToken cancellationToken)
    {
        var start = _timeProvider.GetTimestamp();
        while (true)
        {
            await TryRefreshAsync(cancellationToken).ConfigureAwait(false);
            if (_devices.Find(attempt.Device.InstanceId) is { IsAttached: true })
            {
                return true;
            }

            if (_timeProvider.GetElapsedTime(start) >= SettleTimeout)
            {
                return false;
            }

            await Task.Delay(SettlePollInterval, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<bool> TryRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _devices.RefreshAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (UsbipdException ex)
        {
            LogRefreshFailed(ex);
            return false;
        }
    }

    private void Notify(List<AutoAttachNotice> notices)
    {
        foreach (var notice in notices)
        {
            Notified?.Invoke(this, notice);
        }
    }

    private static UsbipdError ConnectionLost { get; } =
        new(UsbipdErrorKind.ConnectionLost, "The device was lost right after it had been attached.", -1, string.Empty);

    private sealed record Attempt(AutoAttachRule Rule, RuleRuntime Runtime, UsbDevice Device);

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-attach rule {RuleId}: attaching {InstanceId}")]
    private partial void LogAttaching(Guid ruleId, string instanceId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-attach rule {RuleId}: {InstanceId} is attached")]
    private partial void LogAttached(Guid ruleId, string instanceId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-attach rule {RuleId}: waiting for WSL")]
    private partial void LogWaitingForWsl(Guid ruleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-attach rule {RuleId}: {InstanceId} is an input device or hub and not confirmed")]
    private partial void LogNeedsConfirmation(Guid ruleId, string instanceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-attach rule {RuleId}: {InstanceId} was lost right after attaching")]
    private partial void LogLost(Guid ruleId, string? instanceId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-attach rule {RuleId}: next attempt in {Delay} after {Kind} ({Message})")]
    private partial void LogRetry(Guid ruleId, TimeSpan delay, UsbipdErrorKind kind, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-attach rule {RuleId}: paused after {Kind} ({Message})")]
    private partial void LogPaused(Guid ruleId, UsbipdErrorKind kind, string message);

    [LoggerMessage(Level = LogLevel.Error, Message = "Auto-attach rule {RuleId}: unexpected failure")]
    private partial void LogAttemptFailed(Exception exception, Guid ruleId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Auto-attach failed unexpectedly")]
    private partial void LogPassFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Auto-attach could not read the devices")]
    private partial void LogRefreshFailed(Exception exception);
}
