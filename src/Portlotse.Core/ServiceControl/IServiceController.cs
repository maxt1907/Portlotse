namespace Portlotse.Core.ServiceControl;

/// <summary>
/// Queries and starts Windows services. Starting requires administrator rights and shows one UAC prompt.
/// </summary>
public interface IServiceController
{
    /// <inheritdoc cref="IServiceStatusSource.GetStateAsync"/>
    Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken);

    /// <summary>Starts the service elevated and waits until it reports <see cref="ServiceState.Running"/>.</summary>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    Task<ServiceStartResult> StartAsync(string serviceName, CancellationToken cancellationToken);
}

/// <summary>Outcome of <see cref="IServiceController.StartAsync"/>.</summary>
public enum ServiceStartOutcome
{
    /// <summary>The service is running.</summary>
    Started,

    /// <summary>The user declined the UAC prompt.</summary>
    Declined,

    /// <summary>The start command failed (see <see cref="ServiceStartResult.ExitCode"/>).</summary>
    Failed,

    /// <summary>The service did not reach the running state in time.</summary>
    TimedOut,

    /// <summary>The service is not installed.</summary>
    NotInstalled,
}

/// <summary>Result of <see cref="IServiceController.StartAsync"/>.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="ExitCode">Exit code of <c>sc.exe</c>, or <c>-1</c> if it did not run to completion.</param>
public sealed record ServiceStartResult(ServiceStartOutcome Outcome, int ExitCode = -1)
{
    public bool Succeeded => Outcome == ServiceStartOutcome.Started;
}
