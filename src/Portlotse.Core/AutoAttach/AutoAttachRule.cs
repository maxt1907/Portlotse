using System.Text.Json.Serialization;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.AutoAttach;

/// <summary>How a rule recognizes its device.</summary>
public enum RuleMatchType
{
    /// <summary>VID:PID and the serial number of the device: it is recognized at every USB port.</summary>
    SerialNumber,

    /// <summary>
    /// VID:PID and the instance ID. Without a serial number, Windows generates that ID from the USB port, so the device
    /// is only recognized at this port.
    /// </summary>
    Port,
}

/// <summary>Attaches one device to WSL automatically. Stored in the settings.</summary>
public sealed record AutoAttachRule
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary><c>vvvv:pppp</c>.</summary>
    public string VidPid { get; set; } = string.Empty;

    /// <summary>Real serial number; <c>null</c> if the device has none, then <see cref="InstanceId"/> decides.</summary>
    public string? Serial { get; set; }

    /// <summary>The device the rule was created for. Also the key of its alias.</summary>
    public string? InstanceId { get; set; }

    /// <summary>Name of the device when the rule was created, shown while the device is not connected.</summary>
    public string? DeviceName { get; set; }

    public bool Enabled { get; set; } = true;

    /// <summary>The user confirmed that this input device or hub may be taken away from Windows.</summary>
    public bool AllowInputDevice { get; set; }

    [JsonIgnore]
    public RuleMatchType MatchType => string.IsNullOrWhiteSpace(Serial) ? RuleMatchType.Port : RuleMatchType.SerialNumber;

    /// <summary>A rule that could match arbitrary devices is not accepted.</summary>
    [JsonIgnore]
    public bool IsValid =>
        Usbipd.VidPid.TryParse(VidPid, out _) && !(string.IsNullOrWhiteSpace(Serial) && string.IsNullOrWhiteSpace(InstanceId));

    /// <summary>Whether a rule can be created: the device needs a VID:PID.</summary>
    public static bool CanCreateFor(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return device.VidPid is not null;
    }

    public static AutoAttachRule CreateFor(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return new AutoAttachRule
        {
            VidPid = device.VidPid?.ToString() ?? throw new ArgumentException("The device has no VID:PID.", nameof(device)),
            Serial = device.SerialNumber,
            InstanceId = device.InstanceId,
            DeviceName = device.ReportedName ?? (device.Description.Length > 0 ? device.Description : null),
        };
    }

    public bool Matches(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return IsValid
            && string.Equals(device.VidPid?.ToString(), VidPid.Trim(), StringComparison.OrdinalIgnoreCase)
            && (MatchType == RuleMatchType.SerialNumber
                ? string.Equals(device.SerialNumber, Serial, StringComparison.OrdinalIgnoreCase)
                : string.Equals(device.InstanceId, InstanceId, StringComparison.OrdinalIgnoreCase));
    }
}
