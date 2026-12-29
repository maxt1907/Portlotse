using System.Text.RegularExpressions;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// One device from <c>usbipd state</c>, with a few details added. Value equality: two snapshots of the same device are equal
/// if nothing about it changed.
/// </summary>
public sealed partial record UsbDevice
{
    /// <summary>Bus ID (<c>1-3</c>), <see cref="Usbipd.BusId.IncompatibleHub"/>, or <c>null</c> if not connected.</summary>
    public string? BusId { get; init; }

    /// <summary>IP address of the client the device is attached to, or <c>null</c>.</summary>
    public string? ClientIPAddress { get; init; }

    /// <summary>Device name as reported by Windows (may be localized or a comma-separated list for composite devices).</summary>
    public string Description { get; init; } = string.Empty;

    /// <summary>
    /// Product name reported by the device itself, or <c>null</c>. Not from usbipd; added by
    /// <see cref="Devices.DeviceDetailsResolver"/>.
    /// </summary>
    public string? ReportedName { get; init; }

    /// <summary>Name of the vendor, or <c>null</c> if unknown. Added like <see cref="ReportedName"/>.</summary>
    public string? Vendor { get; init; }

    /// <summary>
    /// Name to show unless the user chose one (<see cref="Devices.DeviceAliases"/>): the reported one, then the one from
    /// Windows, then the instance ID.
    /// </summary>
    public string DisplayName => ReportedName ?? (Description.Length > 0 ? Description : InstanceId);

    /// <summary>
    /// The COM ports of a serial device, e.g. <c>COM3</c>, or <c>null</c>. Windows only tells them as part of
    /// <see cref="Description"/>; composite devices can have several.
    /// </summary>
    public string? ComPorts
    {
        get
        {
            var ports = ComPort().Matches(Description);
            return ports.Count == 0 ? null : string.Join(", ", ports.Select(p => p.Groups[1].Value).Distinct());
        }
    }

    /// <summary>PnP instance ID, upper case. Stable identity of the device.</summary>
    public required string InstanceId { get; init; }

    /// <summary>Bound with <c>--force</c>.</summary>
    public bool IsForced { get; init; }

    /// <summary>Registry GUID of a bound device, or <c>null</c>.</summary>
    public Guid? PersistedGuid { get; init; }

    /// <summary>Instance ID of the VBoxUSB stub while attached, or <c>null</c>.</summary>
    public string? StubInstanceId { get; init; }

    /// <summary>Bound ("shared").</summary>
    public bool IsBound => PersistedGuid is not null;

    /// <summary>Present on this computer.</summary>
    public bool IsConnected => BusId is not null;

    /// <summary>Attached to a client.</summary>
    public bool IsAttached => ClientIPAddress is not null;

    /// <summary>Connected behind an incompatible hub.</summary>
    public bool IsBehindIncompatibleHub => string.Equals(BusId, Usbipd.BusId.IncompatibleHub, StringComparison.Ordinal);

    /// <summary>Whether <see cref="BusId"/> can be used for attach/detach/bind/unbind.</summary>
    public bool HasUsableBusId => Usbipd.BusId.IsValid(BusId);

    /// <summary>VID:PID parsed from <see cref="InstanceId"/>, if present.</summary>
    public VidPid? VidPid => Usbipd.VidPid.TryParseInstanceId(InstanceId, out var vidPid) ? vidPid : null;

    /// <summary>
    /// Serial number derived from the last segment of <see cref="InstanceId"/>, or <c>null</c> if Windows
    /// generated that segment (it then contains <c>&amp;</c>, e.g. <c>5&amp;1A2B3C&amp;0&amp;2</c>).
    /// Confirmed by the real captures, see SOURCE.md open question 4.
    /// </summary>
    public string? SerialNumber
    {
        get
        {
            var parts = InstanceId.Split('\\');
            if (parts.Length < 3)
            {
                return null;
            }

            var last = parts[^1];
            return last.Length == 0 || last.Contains('&', StringComparison.Ordinal) ? null : last;
        }
    }

    /// <summary>State derived like the STATE column of <c>usbipd list</c>.</summary>
    public UsbDeviceState State => this switch
    {
        { IsAttached: true } => UsbDeviceState.Attached,
        { IsConnected: false } => UsbDeviceState.Disconnected,
        { IsBehindIncompatibleHub: true } => UsbDeviceState.IncompatibleHub,
        { IsBound: true } => UsbDeviceState.Shared,
        _ => UsbDeviceState.NotShared,
    };

    [GeneratedRegex(@"\((COM[0-9]+)\)", RegexOptions.CultureInvariant)]
    private static partial Regex ComPort();
}
