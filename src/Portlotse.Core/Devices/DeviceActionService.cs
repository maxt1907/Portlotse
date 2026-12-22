using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.Devices;

/// <summary>Whether the user took a device back from WSL, so it must not be attached again automatically.</summary>
public sealed record DeviceRelease(string InstanceId, bool IsReleased);

/// <summary>
/// The user actions on a device, addressed by instance ID. Each action reads the current state first, so a
/// stale bus ID or bind state in the UI never reaches usbipd. After an action the caller refreshes
/// <see cref="DeviceStateService"/> to show the result (also after a failure or cancellation).
/// </summary>
/// <remarks>All methods throw <see cref="UsbipdException"/> or <see cref="OperationCanceledException"/>.</remarks>
public sealed partial class DeviceActionService
{
    private readonly IUsbipdClient _client;
    private readonly DeviceStateService _state;
    private readonly IWslStarter? _wslStarter;
    private readonly ILogger<DeviceActionService> _logger;

    public DeviceActionService(
        IUsbipdClient client,
        DeviceStateService state,
        ILogger<DeviceActionService>? logger = null,
        IWslStarter? wslStarter = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _logger = logger ?? NullLogger<DeviceActionService>.Instance;
        _wslStarter = wslStarter;
    }

    /// <summary>
    /// Raised before a device is detached or unbound, and with <see cref="DeviceRelease.IsReleased"/> <c>false</c> if that
    /// failed or the device is being attached.
    /// </summary>
    public event EventHandler<DeviceRelease>? ReleaseChanged;

    /// <summary>Attaches the device to WSL, binding it and starting WSL (if enabled) first if necessary. No-op if already attached.</summary>
    public Task AttachAsync(string instanceId, CancellationToken cancellationToken) =>
        AttachAsync(instanceId, startWsl: true, cancellationToken);

    /// <summary>Like <see cref="AttachAsync(string, CancellationToken)"/>; without <paramref name="startWsl"/>, WSL is not started even if enabled.</summary>
    public async Task AttachAsync(string instanceId, bool startWsl, CancellationToken cancellationToken)
    {
        LogAction("attach", instanceId);
        ReleaseChanged?.Invoke(this, new DeviceRelease(instanceId, IsReleased: false));
        var device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
        if (device.IsAttached)
        {
            return;
        }

        if (!device.IsBound)
        {
            await _client.BindAsync(BusIdOf(device), force: false, cancellationToken).ConfigureAwait(false);
            device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
        }

        if (startWsl && _wslStarter is not null)
        {
            await _wslStarter.EnsureRunningAsync(cancellationToken).ConfigureAwait(false);
        }

        try
        {
            await _client.AttachAsync(BusIdOf(device), cancellationToken).ConfigureAwait(false);
        }
        catch (UsbipdException ex) when (ex.Kind == UsbipdErrorKind.DeviceAlreadyAttached)
        {
            // The user and an auto-attach rule were at it at the same time.
        }
    }

    /// <summary>Detaches the device; with <paramref name="unbind"/> it is no longer shared afterwards.</summary>
    public Task DetachAsync(string instanceId, bool unbind, CancellationToken cancellationToken)
    {
        LogAction(unbind ? "detach and unbind" : "detach", instanceId);
        return ReleaseAsync(instanceId, async () =>
        {
            var device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
            if (device.IsAttached)
            {
                await _client.DetachAsync(BusIdOf(device), cancellationToken).ConfigureAwait(false);
            }

            if (unbind)
            {
                await UnbindCurrentAsync(instanceId, cancellationToken).ConfigureAwait(false);
            }
        });
    }

    /// <summary>Shares the device. No-op if already shared.</summary>
    public async Task BindAsync(string instanceId, CancellationToken cancellationToken)
    {
        LogAction("bind", instanceId);
        var device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
        if (!device.IsBound)
        {
            await _client.BindAsync(BusIdOf(device), force: false, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Shares the device with <c>--force</c>. No-op if already force-shared.</summary>
    public async Task ForceShareAsync(string instanceId, CancellationToken cancellationToken)
    {
        LogAction("force share", instanceId);
        var device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
        if (!device.IsForced)
        {
            await _client.BindAsync(BusIdOf(device), force: true, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Stops sharing the device (also while it is not connected). No-op if not shared.</summary>
    public Task UnbindAsync(string instanceId, CancellationToken cancellationToken)
    {
        LogAction("unbind", instanceId);
        return ReleaseAsync(instanceId, () => UnbindCurrentAsync(instanceId, cancellationToken));
    }

    /// <summary>
    /// Stops sharing the given devices as far as they are still shared and not connected
    /// (a device plugged in again in the meantime stays shared).
    /// </summary>
    public async Task UnbindSavedAsync(IReadOnlyCollection<string> instanceIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(instanceIds);
        LogUnbindSaved(instanceIds.Count);
        var ids = instanceIds.ToHashSet(DeviceDiff.KeyComparer);
        await _state.RefreshAsync(cancellationToken).ConfigureAwait(false);
        var guids = _state.Devices
            .Where(d => !d.IsConnected && ids.Contains(d.InstanceId))
            .Select(d => d.PersistedGuid)
            .OfType<Guid>()
            .ToList();
        if (guids.Count == 0)
        {
            return;
        }

        await _client.UnbindByGuidsAsync(guids, cancellationToken).ConfigureAwait(false);

        // The exit code of the batch only covers its last command.
        await _state.RefreshAsync(cancellationToken).ConfigureAwait(false);
        var remaining = _state.Devices.Count(d => d.PersistedGuid is { } guid && guids.Contains(guid));
        if (remaining > 0)
        {
            throw new UsbipdException(new UsbipdError(
                UsbipdErrorKind.UnbindIncomplete, $"{remaining} of {guids.Count} devices are still shared.", -1, string.Empty));
        }
    }

    /// <summary>Announces the release first: the device change is noticed while the action is still running.</summary>
    private async Task ReleaseAsync(string instanceId, Func<Task> action)
    {
        ReleaseChanged?.Invoke(this, new DeviceRelease(instanceId, IsReleased: true));
        try
        {
            await action().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // A device that was detached before the failure stays released.
            if (_state.Find(instanceId) is null or { IsAttached: true })
            {
                ReleaseChanged?.Invoke(this, new DeviceRelease(instanceId, IsReleased: false));
            }

            throw;
        }
    }

    private async Task UnbindCurrentAsync(string instanceId, CancellationToken cancellationToken)
    {
        var device = await ReadAsync(instanceId, cancellationToken).ConfigureAwait(false);
        if (device.PersistedGuid is not { } guid)
        {
            return;
        }

        if (device.HasUsableBusId)
        {
            await _client.UnbindAsync(BusIdOf(device), cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await _client.UnbindByGuidAsync(guid, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<UsbDevice> ReadAsync(string instanceId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        await _state.RefreshAsync(cancellationToken).ConfigureAwait(false);
        return _state.Find(instanceId) ?? throw NotFound($"Device '{instanceId}' is not in the usbipd state.");
    }

    private static string BusIdOf(UsbDevice device) =>
        device.HasUsableBusId ? device.BusId! : throw NotFound($"Device '{device.InstanceId}' has no usable bus ID.");

    private static UsbipdException NotFound(string message) =>
        new(new UsbipdError(UsbipdErrorKind.DeviceNotFound, message, -1, string.Empty));

    [LoggerMessage(Level = LogLevel.Information, Message = "Device action: {Action} {InstanceId}")]
    private partial void LogAction(string action, string instanceId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device action: unbind {Count} saved device(s)")]
    private partial void LogUnbindSaved(int count);
}
