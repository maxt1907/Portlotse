namespace Portlotse.Core.Devices;

/// <summary>What Windows knows about the kind of a device.</summary>
/// <param name="Classes">
/// Setup class names (<c>DEVPKEY_Device_Class</c>, e.g. <c>HIDClass</c>, <c>Ports</c>; not localized) of the device and
/// all its child devices. The children matter: a composite device itself only has the class <c>USB</c>.
/// </param>
/// <param name="CompatibleIds">Compatible IDs of the device, which contain its USB class (e.g. <c>USB\Class_09</c>).</param>
public sealed record DeviceClassInfo(IReadOnlyList<string> Classes, IReadOnlyList<string> CompatibleIds);

/// <summary>Looks up the device class in Windows.</summary>
public interface IDeviceClassProvider
{
    /// <summary>
    /// Returns the class information, or <c>null</c> if Windows does not know the device or its class. Never throws
    /// except for cancellation.
    /// </summary>
    Task<DeviceClassInfo?> GetAsync(string instanceId, CancellationToken cancellationToken);
}

/// <summary>Knows nothing, so the name heuristic is used (demo mode).</summary>
public sealed class NullDeviceClassProvider : IDeviceClassProvider
{
    /// <inheritdoc />
    public Task<DeviceClassInfo?> GetAsync(string instanceId, CancellationToken cancellationToken) =>
        Task.FromResult<DeviceClassInfo?>(null);
}
