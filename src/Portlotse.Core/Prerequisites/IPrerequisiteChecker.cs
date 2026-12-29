namespace Portlotse.Core.Prerequisites;

/// <summary>
/// Checks on startup whether usbipd-win (≥ 5.0), its service and WSL are available.
/// </summary>
public interface IPrerequisiteChecker
{
    /// <summary>Runs all checks. Never throws for a missing component.</summary>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    Task<PrerequisiteReport> CheckAsync(CancellationToken cancellationToken);
}
