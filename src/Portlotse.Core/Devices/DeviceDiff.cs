using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Computes <see cref="DeviceChangeSet"/>s. Pure function; the order of devices is irrelevant
/// (usbipd sorts by instance ID, but Portlotse does not rely on it).
/// </summary>
public static class DeviceDiff
{
    /// <summary>Instance IDs are case-insensitive in Windows.</summary>
    public static StringComparer KeyComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Compares two snapshots. Duplicate instance IDs within one snapshot: the first one wins.</summary>
    public static DeviceChangeSet Compute(IEnumerable<UsbDevice> previous, IEnumerable<UsbDevice> current)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        var oldByKey = ToDictionary(previous);
        var newByKey = ToDictionary(current);

        var added = new List<UsbDevice>();
        var changed = new List<DeviceChange>();
        foreach (var (key, device) in newByKey)
        {
            if (!oldByKey.TryGetValue(key, out var old))
            {
                added.Add(device);
            }
            else if (old != device)
            {
                changed.Add(new DeviceChange(old, device));
            }
        }

        var removed = oldByKey.Where(kv => !newByKey.ContainsKey(kv.Key)).Select(kv => kv.Value).ToList();

        return added.Count == 0 && removed.Count == 0 && changed.Count == 0
            ? DeviceChangeSet.Empty
            : new DeviceChangeSet(added, removed, changed);
    }

    /// <summary>Removes duplicate instance IDs, keeping the first occurrence and the original order.</summary>
    internal static List<UsbDevice> Distinct(IEnumerable<UsbDevice> devices) =>
        devices.DistinctBy(d => d.InstanceId, KeyComparer).ToList();

    private static Dictionary<string, UsbDevice> ToDictionary(IEnumerable<UsbDevice> devices)
    {
        var result = new Dictionary<string, UsbDevice>(KeyComparer);
        foreach (var device in devices)
        {
            result.TryAdd(device.InstanceId, device);
        }

        return result;
    }
}
