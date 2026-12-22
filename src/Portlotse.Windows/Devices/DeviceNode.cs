using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;
using Windows.Win32.Foundation;

namespace Portlotse.Windows.Devices;

/// <summary>
/// CfgMgr calls for one device node. They are synchronous and can wait for a running device installation, so they must
/// not run on the UI thread.
/// </summary>
internal static class DeviceNode
{
    public static unsafe CONFIGRET Locate(string instanceId, CM_LOCATE_DEVNODE_FLAGS flags, out uint node)
    {
        fixed (char* id = instanceId)
        {
            return PInvoke.CM_Locate_DevNode(out node, new PWSTR(id), flags);
        }
    }

    /// <summary>Reads a string or string list property; empty if it is not set.</summary>
    public static string[] ReadStrings(uint node, in DEVPROPKEY key)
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
}
