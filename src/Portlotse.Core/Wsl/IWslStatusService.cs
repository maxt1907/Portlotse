namespace Portlotse.Core.Wsl;

/// <summary>Reads the WSL status. Never throws for a missing or broken WSL; that is reported in the result.</summary>
public interface IWslStatusService
{
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken);
}
