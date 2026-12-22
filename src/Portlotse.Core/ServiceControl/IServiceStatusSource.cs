namespace Portlotse.Core.ServiceControl;

/// <summary>
/// Reads the state of a Windows service (on Windows: <c>System.ServiceProcess.ServiceController</c>).
/// Never needs administrator rights.
/// </summary>
public interface IServiceStatusSource
{
    /// <summary>Returns the current state; <see cref="ServiceState.NotInstalled"/> if the service does not exist.</summary>
    Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken);
}
