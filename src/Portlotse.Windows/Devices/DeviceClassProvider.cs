using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Devices;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Foundation;

namespace Portlotse.Windows.Devices;

/// <summary><see cref="IDeviceClassProvider"/> via CfgMgr: reads the device node and all its descendants.</summary>
public sealed partial class DeviceClassProvider : IDeviceClassProvider
{
    /// <summary>Far more than any real USB device has; guards against walking a huge tree.</summary>
    private const int MaximumNodes = 256;

    private readonly ILogger<DeviceClassProvider> _logger;

    public DeviceClassProvider(ILogger<DeviceClassProvider>? logger = null)
    {
        _logger = logger ?? NullLogger<DeviceClassProvider>.Instance;
    }

    /// <inheritdoc />
    public Task<DeviceClassInfo?> GetAsync(string instanceId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instanceId);

        // CfgMgr calls are synchronous and can wait for a running device installation.
        return Task.Run(() => Query(instanceId), cancellationToken);
    }

    private unsafe DeviceClassInfo? Query(string instanceId)
    {
        uint root;
        CONFIGRET result;
        fixed (char* id = instanceId)
        {
            // Finds only devices that are present.
            result = PInvoke.CM_Locate_DevNode(out root, new PWSTR(id), CM_LOCATE_DEVNODE_FLAGS.CM_LOCATE_DEVNODE_NORMAL);
        }

        if (result != CONFIGRET.CR_SUCCESS)
        {
            LogNotFound(instanceId, (uint)result);
            return null;
        }

        var classes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pending = new Queue<uint>([root]);
        for (var visited = 0; visited < MaximumNodes && pending.TryDequeue(out var node); visited++)
        {
            classes.UnionWith(ReadStrings(node, PInvoke.DEVPKEY_Device_Class));
            for (var next = PInvoke.CM_Get_Child(out var child, node, 0);
                next == CONFIGRET.CR_SUCCESS;
                next = PInvoke.CM_Get_Sibling(out child, child, 0))
            {
                pending.Enqueue(child);
            }
        }

        return new DeviceClassInfo([.. classes], ReadStrings(root, PInvoke.DEVPKEY_Device_CompatibleIds));
    }

    /// <summary>Reads a string or string list property; empty if it is not set.</summary>
    private static string[] ReadStrings(uint node, in DEVPROPKEY key)
    {
        uint size = 0;
        if (PInvoke.CM_Get_DevNode_Property(node, key, out _, default, ref size, 0) != CONFIGRET.CR_BUFFER_SMALL || size == 0)
        {
            return [];
        }

        var buffer = new byte[size];
        if (PInvoke.CM_Get_DevNode_Property(node, key, out _, buffer, ref size, 0) != CONFIGRET.CR_SUCCESS)
        {
            return [];
        }

        return new string(MemoryMarshal.Cast<byte, char>(buffer.AsSpan(0, (int)size)))
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No device node for {InstanceId} (CONFIGRET {Result})")]
    private partial void LogNotFound(string instanceId, uint result);
}
