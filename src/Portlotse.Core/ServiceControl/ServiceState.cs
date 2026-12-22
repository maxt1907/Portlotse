namespace Portlotse.Core.ServiceControl;

/// <summary>State of a Windows service.</summary>
public enum ServiceState
{
    /// <summary>The state could not be determined.</summary>
    Unknown,

    /// <summary>No service with that name is installed.</summary>
    NotInstalled,

    Stopped,

    StartPending,

    StopPending,

    Running,

    ContinuePending,

    PausePending,

    Paused,
}
