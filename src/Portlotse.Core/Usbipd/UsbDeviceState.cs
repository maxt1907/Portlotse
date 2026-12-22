namespace Portlotse.Core.Usbipd;

/// <summary>
/// State of a device as Portlotse presents it, derived from <c>usbipd state</c>
/// the same way <c>usbipd list</c> derives its STATE column.
/// </summary>
public enum UsbDeviceState
{
    /// <summary>Connected, not bound.</summary>
    NotShared,

    /// <summary>Connected and bound ("shared"), not attached.</summary>
    Shared,

    /// <summary>Bound and attached to a client (WSL).</summary>
    Attached,

    /// <summary>Bound, but currently not connected to this computer.</summary>
    Disconnected,

    /// <summary>Connected behind a hub usbipd cannot handle; cannot be bound or attached.</summary>
    IncompatibleHub,
}
