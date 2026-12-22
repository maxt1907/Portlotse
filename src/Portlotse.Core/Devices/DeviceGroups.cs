using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>A shared device that is not plugged in, with the time it was last seen connected.</summary>
public sealed record SavedDevice(UsbDevice Device, DateTimeOffset? LastSeen);

/// <summary>The groups of the device list. Attached devices are connected, so they are in both of those groups.</summary>
/// <param name="Attached">Attached to WSL.</param>
/// <param name="Connected">Plugged in.</param>
/// <param name="Saved">Shared but not plugged in: most recently seen first, never seen last.</param>
public sealed record DeviceGroups(
    IReadOnlyList<UsbDevice> Attached,
    IReadOnlyList<UsbDevice> Connected,
    IReadOnlyList<SavedDevice> Saved)
{
    /// <summary>How many saved devices are shown before the user asks for all of them.</summary>
    public const int SavedLimit = 20;

    public static DeviceGroups Create(IReadOnlyList<UsbDevice> devices, Func<string, DateTimeOffset?> lastSeen)
    {
        ArgumentNullException.ThrowIfNull(devices);
        ArgumentNullException.ThrowIfNull(lastSeen);

        // Attached implies connected in usbipd; do not lose the device should that ever not hold.
        var connected = devices.Where(d => d.IsConnected || d.IsAttached).ToList();
        var saved = devices
            .Where(d => !d.IsConnected && !d.IsAttached)
            .Select(d => new SavedDevice(d, lastSeen(d.InstanceId)))
            .OrderByDescending(s => s.LastSeen ?? DateTimeOffset.MinValue)
            .ThenBy(s => s.Device.Description, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(s => s.Device.InstanceId, StringComparer.Ordinal)
            .ToList();
        return new DeviceGroups(connected.Where(d => d.IsAttached).ToList(), connected, saved);
    }
}
