using Portlotse.Core.Usbipd;

namespace Portlotse.Core.AutoAttach;

/// <summary>What a rule is doing right now.</summary>
public enum AutoAttachStatus
{
    /// <summary>The device is not connected.</summary>
    NotConnected,

    /// <summary>The rule is turned off.</summary>
    Disabled,

    /// <summary>The device is connected, but auto-attach is paused or usbipd is not ready.</summary>
    Inactive,

    /// <summary>The device is attached as soon as a WSL 2 distribution runs.</summary>
    WaitingForWsl,

    Attaching,

    Attached,

    /// <summary>The user detached the device. It is attached again when it is plugged in the next time.</summary>
    Released,

    /// <summary>Attaching failed and is tried again shortly.</summary>
    Retrying,

    /// <summary>Attaching failed repeatedly; the rule waits for <see cref="AutoAttachService.Retry"/>.</summary>
    Paused,

    /// <summary>The device is an input device or hub, which the user has not confirmed.</summary>
    NeedsConfirmation,

    /// <summary>The device is connected to a hub usbipd cannot handle.</summary>
    IncompatibleHub,
}

/// <summary>State of a rule.</summary>
/// <param name="Status">Current status.</param>
/// <param name="Error">Last failure while retrying or paused.</param>
public sealed record AutoAttachState(AutoAttachStatus Status, UsbipdError? Error = null);

public enum AutoAttachNoticeKind
{
    /// <summary>A device was attached automatically.</summary>
    Attached,

    /// <summary>A rule was paused because attaching failed.</summary>
    Paused,
}

/// <summary>Something the user should be told.</summary>
public sealed record AutoAttachNotice(AutoAttachNoticeKind Kind, AutoAttachRule Rule, UsbDevice? Device, UsbipdError? Error = null);
