using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>Which actions make sense for a device in its current state.</summary>
/// <param name="CanAttach">Attach to WSL (binding first if needed).</param>
/// <param name="CanDetach">Detach from WSL.</param>
/// <param name="CanBind">Share the device.</param>
/// <param name="CanUnbind">Stop sharing the device (detaches it first if attached).</param>
/// <param name="CanForceShare">Share with <c>bind --force</c>, taking the device away from Windows.</param>
public readonly record struct DeviceActions(bool CanAttach, bool CanDetach, bool CanBind, bool CanUnbind, bool CanForceShare)
{
    public static DeviceActions For(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        var state = device.State;
        return new DeviceActions(
            CanAttach: device.HasUsableBusId && state is UsbDeviceState.NotShared or UsbDeviceState.Shared,
            CanDetach: device.HasUsableBusId && state == UsbDeviceState.Attached,
            CanBind: device.HasUsableBusId && state == UsbDeviceState.NotShared && !device.IsBound,
            CanUnbind: device.IsBound,
            CanForceShare: device.HasUsableBusId && !device.IsForced && state is UsbDeviceState.NotShared or UsbDeviceState.Shared);
    }
}
