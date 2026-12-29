namespace Portlotse.Core.Usbipd;

/// <summary>
/// Typed usbipd failures, mapped from <c>usbipd: error: …</c> lines, warnings and exit codes
/// (catalogue in tests/Fixtures/SOURCE.md, section 4). The UI localizes these.
/// </summary>
public enum UsbipdErrorKind
{
    /// <summary>Not recognized; show <see cref="UsbipdError.Message"/> verbatim and log it.</summary>
    Unknown,

    // --- Invocation ---

    /// <summary>usbipd.exe could not be started.</summary>
    ExecutableNotFound,

    /// <summary>usbipd did not finish within its timeout and was killed.</summary>
    Timeout,

    /// <summary>usbipd reported "Canceled." (exit code 4).</summary>
    Canceled,

    /// <summary>Command line rejected (exit code 2). Indicates a Portlotse bug or an incompatible usbipd version.</summary>
    InvalidArguments,

    /// <summary>Output could not be parsed (e.g. invalid <c>state</c> JSON).</summary>
    InvalidOutput,

    /// <summary>Administrator rights required (exit code 3).</summary>
    AccessDenied,

    /// <summary>The user declined the UAC prompt.</summary>
    ElevationDeclined,

    // --- Device selection ---

    /// <summary>No device with the given bus ID, GUID or hardware ID.</summary>
    DeviceNotFound,

    /// <summary>Several devices share the hardware ID; a bus ID is required.</summary>
    MultipleDevicesFound,

    /// <summary>The device must be bound ("shared") before it can be attached.</summary>
    DeviceNotShared,

    /// <summary>The device is already attached to a client.</summary>
    DeviceAlreadyAttached,

    /// <summary>Tried to manipulate a VBoxUSB stub device.</summary>
    StubDevice,

    // --- Host ---

    /// <summary>The usbipd service is not running.</summary>
    ServiceNotRunning,

    /// <summary>The VBoxUsbMon driver is missing, not running or of an unsupported version.</summary>
    DriverProblem,

    /// <summary>usbipd-win was installed without the WSL feature, or not on a local drive.</summary>
    WslSupportNotInstalled,

    // --- WSL ---

    /// <summary>WSL 2 is not available on this computer.</summary>
    WslNotAvailable,

    /// <summary>No WSL distribution is installed.</summary>
    NoWslDistribution,

    /// <summary>No WSL 2 distribution is installed (only WSL 1).</summary>
    NoWsl2Distribution,

    /// <summary>No WSL 2 distribution is running.</summary>
    WslNotRunning,

    /// <summary>Portlotse could not start the default WSL distribution (or it is not a WSL 2 distribution).</summary>
    WslStartFailed,

    /// <summary>The WSL kernel lacks USB/IP support, or <c>vhci_hcd</c>/<c>modprobe</c> are unavailable.</summary>
    WslKernelNotCapable,

    /// <summary>usbipd could not prepare the WSL side (mount, usbip tool, networking mode, host address).</summary>
    WslSetupFailed,

    // --- Attach / detach ---

    /// <summary>Attach failed and usbipd suspects a firewall blocking TCP port 3240.</summary>
    FirewallBlocked,

    /// <summary>Attach failed because Windows uses the device; <c>bind --force</c> may help.</summary>
    DeviceBusy,

    /// <summary>Attach failed for another reason.</summary>
    AttachFailed,

    /// <summary>The device was lost right after it had been attached automatically.</summary>
    ConnectionLost,

    /// <summary>Detach failed.</summary>
    DetachFailed,

    /// <summary>After removing several shares, some of them are still there.</summary>
    UnbindIncomplete,
}
