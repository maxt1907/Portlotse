using Portlotse.Core.AutoAttach;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>A name the user gave a device.</summary>
public sealed record DeviceAlias(string InstanceId, string Name);

/// <summary>
/// The names to show for devices: the user's own one if there is one, otherwise <see cref="UsbDevice.DisplayName"/>.
/// Like a rule, the name follows a device with a serial number to every port; without one, it belongs to the port.
/// </summary>
public sealed class DeviceAliases
{
    public const int MaximumLength = 100;

    private readonly SettingsService _settings;

    public DeviceAliases(SettingsService settings)
    {
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
    }

    /// <summary>The user's name for the device, or <c>null</c>.</summary>
    public string? Get(string? instanceId) =>
        _settings.Current.DeviceAliases.FirstOrDefault(a => DeviceDiff.KeyComparer.Equals(a.InstanceId, instanceId))?.Name;

    public string NameOf(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return Get(device.InstanceId) ?? device.DisplayName;
    }

    /// <summary>Name of the device of a rule, also while it is not connected.</summary>
    public string NameOf(AutoAttachRule rule, UsbDevice? device = null)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return Get(device?.InstanceId ?? rule.InstanceId) ?? device?.DisplayName ?? rule.DeviceName ?? rule.VidPid;
    }

    /// <summary>Sets the name; an empty one removes it.</summary>
    public void Set(string instanceId, string? name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        name = name?.Trim() ?? string.Empty;
        if (name.Length > MaximumLength)
        {
            name = name[..MaximumLength];
        }

        if ((Get(instanceId) ?? string.Empty) == name)
        {
            return;
        }

        _settings.Update(s =>
        {
            var aliases = s.DeviceAliases.Where(a => !DeviceDiff.KeyComparer.Equals(a.InstanceId, instanceId));
            return s with { DeviceAliases = name.Length == 0 ? [.. aliases] : [.. aliases, new DeviceAlias(instanceId, name)] };
        });
    }
}
