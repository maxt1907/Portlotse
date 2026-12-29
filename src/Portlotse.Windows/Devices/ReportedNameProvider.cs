using Portlotse.Core.Devices;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;

namespace Portlotse.Windows.Devices;

/// <summary><see cref="IReportedNameProvider"/> via CfgMgr (<c>DEVPKEY_Device_BusReportedDeviceDesc</c>).</summary>
public sealed class ReportedNameProvider : IReportedNameProvider
{
    /// <inheritdoc />
    public Task<string?> GetAsync(string instanceId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);
        return Task.Run(() => Query(instanceId), cancellationToken);
    }

    private static string? Query(string instanceId) =>
        // Phantom: also finds devices that are unplugged or attached to WSL.
        DeviceNode.Locate(instanceId, CM_LOCATE_DEVNODE_FLAGS.CM_LOCATE_DEVNODE_PHANTOM, out var node) == CONFIGRET.CR_SUCCESS
            ? DeviceNode.ReadStrings(node, PInvoke.DEVPKEY_Device_BusReportedDeviceDesc).FirstOrDefault()
            : null;
}
