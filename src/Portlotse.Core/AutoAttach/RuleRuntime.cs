using Portlotse.Core.Usbipd;

namespace Portlotse.Core.AutoAttach;

internal enum ReleaseState
{
    None,

    /// <summary>The user is detaching the device; it may still be attached.</summary>
    Requested,

    /// <summary>The device was seen detached.</summary>
    Done,
}

/// <summary>What <see cref="AutoAttachService"/> remembers about an enabled rule. Not persisted, not thread-safe.</summary>
internal sealed class RuleRuntime
{
    private bool _isPresent;
    private long? _absentSince;
    private bool _wasAttached;
    private long? _attachedAt;
    private long _releasedAt;
    private long _delayStart;
    private TimeSpan _delay;

    /// <summary>The device last seen.</summary>
    public string? InstanceId { get; private set; }

    /// <summary>WSL may be started for this device: it was plugged in, not lost while attached.</summary>
    public bool MayStartWsl { get; set; } = true;

    public bool IsWaitingForWsl { get; set; }

    public bool NeedsConfirmation { get; set; }

    public ReleaseState Release { get; set; }

    public int Failures { get; set; }

    public bool IsPaused { get; set; }

    public UsbipdError? Error { get; set; }

    public void ClearFailures()
    {
        Failures = 0;
        IsPaused = false;
        Error = null;
        _delay = TimeSpan.Zero;
    }

    public void SetDelay(TimeSpan delay, TimeProvider time)
    {
        _delayStart = time.GetTimestamp();
        _delay = delay;
    }

    public TimeSpan GetRemainingDelay(TimeProvider time)
    {
        var remaining = _delay - time.GetElapsedTime(_delayStart);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    /// <summary>The rule attached the device.</summary>
    public void SetAttached(TimeProvider time)
    {
        _attachedAt = time.GetTimestamp();
        _wasAttached = true;
        IsWaitingForWsl = false;
        MayStartWsl = false;
        Error = null;
        _delay = TimeSpan.Zero;
    }

    /// <summary>
    /// Takes over the state of the device (<c>null</c>: not connected). Returns whether the rule lost it right after
    /// attaching it.
    /// </summary>
    public bool Observe(UsbDevice? device, TimeProvider time)
    {
        if (device is { IsAttached: true })
        {
            if (Release == ReleaseState.Done || (Release == ReleaseState.Requested && !_wasAttached))
            {
                // Attached again by other means.
                Release = ReleaseState.None;
            }

            if (IsPaused)
            {
                ClearFailures();
            }

            InstanceId = device.InstanceId;
            _isPresent = true;
            _wasAttached = true;
            MayStartWsl = false;
            IsWaitingForWsl = false;
            return false;
        }

        if (Release == ReleaseState.Requested)
        {
            Release = ReleaseState.Done;
            _releasedAt = time.GetTimestamp();
        }

        var isLostEarly = false;
        if (_wasAttached)
        {
            _wasAttached = false;
            if (_attachedAt is { } attachedAt && time.GetElapsedTime(attachedAt) < AutoAttachService.StableTime)
            {
                isLostEarly = Release == ReleaseState.None;
            }
            else
            {
                Failures = 0;
            }

            _attachedAt = null;
        }

        if (device is null)
        {
            if (_isPresent)
            {
                _isPresent = false;
                _absentSince = time.GetTimestamp();
                IsWaitingForWsl = false;
                NeedsConfirmation = false;
            }

            return isLostEarly;
        }

        InstanceId = device.InstanceId;
        if (!_isPresent)
        {
            _isPresent = true;
            if (_absentSince is { } since)
            {
                var absence = time.GetElapsedTime(since);
                if (absence >= AutoAttachService.ReconnectTime
                    || time.GetElapsedTime(_releasedAt, since) >= AutoAttachService.ReconnectTime)
                {
                    Release = ReleaseState.None;
                }

                MayStartWsl |= absence >= AutoAttachService.WslStartGap;
            }
        }

        return isLostEarly;
    }
}
