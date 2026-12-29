using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Remembers in which order devices were plugged in, for the tray menu. Kept in memory only: devices that are already
/// there when Portlotse starts count as plugged in at the same time. Create it before the first refresh. Thread-safe.
/// </summary>
public sealed class RecentDevices : IDisposable
{
    private readonly DeviceStateService _state;
    private readonly Lock _lock = new();
    private Dictionary<string, int> _order = new(DeviceDiff.KeyComparer);
    private int _last;

    public RecentDevices(DeviceStateService state)
    {
        _state = state ?? throw new ArgumentNullException(nameof(state));
        _state.DevicesChanged += OnDevicesChanged;
    }

    /// <summary>
    /// The devices that can be attached to WSL, the most recently connected ones first. Among those connected at the same
    /// time, shared devices come first: they were used with WSL before.
    /// </summary>
    public IReadOnlyList<UsbDevice> GetAttachable(int maximum)
    {
        var devices = _state.Devices.Where(d => DeviceActions.For(d).CanAttach);
        lock (_lock)
        {
            return devices
                .OrderByDescending(d => _order.GetValueOrDefault(d.InstanceId))
                .ThenByDescending(d => d.IsBound)
                .Take(maximum)
                .ToList();
        }
    }

    /// <inheritdoc />
    public void Dispose() => _state.DevicesChanged -= OnDevicesChanged;

    private void OnDevicesChanged(object? sender, DeviceChangeSet e)
    {
        lock (_lock)
        {
            _last++;
            var order = new Dictionary<string, int>(DeviceDiff.KeyComparer);
            foreach (var device in _state.Devices.Where(d => d.IsConnected))
            {
                order[device.InstanceId] = _order.GetValueOrDefault(device.InstanceId, _last);
            }

            _order = order;
        }
    }
}
