namespace Portlotse.Core.Prerequisites;

/// <summary>
/// Overall result of the startup check. If several problems exist, the first one in this order is reported.
/// </summary>
public enum PrerequisiteStatus
{
    /// <summary>Everything is in place.</summary>
    Ok,

    /// <summary>usbipd.exe not found (or its service is not installed).</summary>
    UsbipdMissing,

    /// <summary>usbipd is older than <see cref="PrerequisiteReport.MinimumUsbipdVersion"/> or its version is unreadable.</summary>
    UsbipdOutdated,

    /// <summary>The usbipd service is installed but not running.</summary>
    ServiceStopped,

    /// <summary>WSL is not installed.</summary>
    WslMissing,
}
