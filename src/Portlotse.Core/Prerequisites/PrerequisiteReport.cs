using Portlotse.Core.ServiceControl;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.Prerequisites;

/// <summary>
/// Result of <see cref="IPrerequisiteChecker.CheckAsync"/>.
/// </summary>
public sealed record PrerequisiteReport
{
    /// <summary>Oldest supported usbipd-win version.</summary>
    public static Version MinimumUsbipdVersion { get; } = new(5, 0);

    /// <summary>Name of the usbipd Windows service (display name "USBIP Device Host").</summary>
    public const string UsbipdServiceName = "usbipd";

    public required PrerequisiteStatus Status { get; init; }

    /// <summary>Absolute path of usbipd.exe, if found. Use it for all usbipd calls.</summary>
    public string? UsbipdPath { get; init; }

    /// <summary>Installed usbipd version, if readable.</summary>
    public Version? UsbipdVersion { get; init; }

    /// <summary>State of the usbipd service (<see cref="ServiceState.Unknown"/> if not checked).</summary>
    public ServiceState ServiceState { get; init; }

    /// <summary>WSL status, or <c>null</c> if not checked.</summary>
    public WslStatus? Wsl { get; init; }

    /// <summary>Whether winget is available; only checked when usbipd is missing or outdated.</summary>
    public bool WingetAvailable { get; init; }

    public bool IsOk => Status == PrerequisiteStatus.Ok;
}
