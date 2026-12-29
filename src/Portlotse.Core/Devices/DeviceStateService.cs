using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Holds the current device list and reports differences when it is refreshed.
/// Thread-safe; refreshes are serialized so snapshots are applied in order.
/// </summary>
public sealed partial class DeviceStateService : IDisposable
{
    private readonly IUsbipdClient _client;
    private readonly LastSeenStore? _lastSeen;
    private readonly DeviceDetailsResolver? _details;
    private readonly ILogger<DeviceStateService> _logger;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly Lock _lock = new();
    private IReadOnlyList<UsbDevice> _devices = [];

    public DeviceStateService(
        IUsbipdClient client,
        LastSeenStore? lastSeen = null,
        DeviceDetailsResolver? details = null,
        ILogger<DeviceStateService>? logger = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _lastSeen = lastSeen;
        _details = details;
        _logger = logger ?? NullLogger<DeviceStateService>.Instance;
    }

    /// <summary>
    /// Raised after the list changed, with the differences. Raised on the thread that performed the update;
    /// UI subscribers must marshal to their dispatcher.
    /// </summary>
    public event EventHandler<DeviceChangeSet>? DevicesChanged;

    /// <summary>Current snapshot (immutable).</summary>
    public IReadOnlyList<UsbDevice> Devices
    {
        get
        {
            lock (_lock)
            {
                return _devices;
            }
        }
    }

    /// <summary>Finds a device by instance ID (case-insensitive).</summary>
    public UsbDevice? Find(string instanceId) =>
        Devices.FirstOrDefault(d => DeviceDiff.KeyComparer.Equals(d.InstanceId, instanceId));

    /// <summary>Reads <c>usbipd state</c>, adds the details of the devices and applies it.</summary>
    /// <exception cref="UsbipdException">usbipd failed; the current list is kept.</exception>
    public async Task<DeviceChangeSet> RefreshAsync(CancellationToken cancellationToken)
    {
        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var devices = await _client.GetStateAsync(cancellationToken).ConfigureAwait(false);
            if (_details is not null)
            {
                devices = await _details.AddDetailsAsync(devices, cancellationToken).ConfigureAwait(false);
            }

            return Apply(devices);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    /// <summary>Replaces the current list with <paramref name="devices"/> and returns the differences.</summary>
    public DeviceChangeSet Apply(IEnumerable<UsbDevice> devices)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var snapshot = DeviceDiff.Distinct(devices);

        DeviceChangeSet changes;
        lock (_lock)
        {
            changes = DeviceDiff.Compute(_devices, snapshot);
            _devices = snapshot.AsReadOnly();
        }

        // Before the event, so subscribers see the current times.
        _lastSeen?.Observe(snapshot);

        if (!changes.IsEmpty)
        {
            LogChanged(changes.Added.Count, changes.Removed.Count, changes.Changed.Count);
            DevicesChanged?.Invoke(this, changes);
        }

        return changes;
    }

    /// <inheritdoc />
    public void Dispose() => _refreshGate.Dispose();

    [LoggerMessage(Level = LogLevel.Debug, Message = "Devices changed: {Added} added, {Removed} removed, {Changed} changed")]
    private partial void LogChanged(int added, int removed, int changed);
}
