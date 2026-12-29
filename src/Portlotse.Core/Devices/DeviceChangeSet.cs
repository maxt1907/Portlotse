using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>A device whose properties changed between two snapshots.</summary>
public sealed record DeviceChange(UsbDevice Previous, UsbDevice Current);

/// <summary>
/// Differences between two device snapshots, keyed by <see cref="UsbDevice.InstanceId"/>.
/// </summary>
public sealed record DeviceChangeSet(
    IReadOnlyList<UsbDevice> Added,
    IReadOnlyList<UsbDevice> Removed,
    IReadOnlyList<DeviceChange> Changed)
{
    public static DeviceChangeSet Empty { get; } = new([], [], []);

    public bool IsEmpty => Added.Count == 0 && Removed.Count == 0 && Changed.Count == 0;
}
