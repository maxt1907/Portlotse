using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>Filter of the device list.</summary>
public static class DeviceSearch
{
    /// <summary>
    /// Whether every word of <paramref name="query"/> occurs in one of the names of the device (the user's, the reported
    /// one, the one from Windows, which contains the COM port), its vendor or its VID:PID. An empty query matches everything.
    /// </summary>
    public static bool Matches(string? query, UsbDevice device, string? alias)
    {
        ArgumentNullException.ThrowIfNull(device);
        string?[] texts = [alias, device.DisplayName, device.Description, device.Vendor, device.VidPid?.ToString()];
        return (query ?? string.Empty)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .All(word => texts.Any(t => t?.Contains(word, StringComparison.OrdinalIgnoreCase) == true));
    }
}
