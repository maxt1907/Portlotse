namespace Portlotse.Core.Processes;

/// <summary>
/// Runs a program in its own visible console window (e.g. winget, which may ask questions and requests UAC itself).
/// Output is not captured.
/// </summary>
public interface IVisibleProcessRunner
{
    /// <summary>Starts the program and waits for it to exit.</summary>
    /// <param name="timeout">Maximum run time; on expiry the process tree is killed.</param>
    /// <exception cref="ProcessStartException">The program could not be started.</exception>
    /// <exception cref="OperationCanceledException">Canceled; the process tree is killed.</exception>
    Task<VisibleProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>Outcome of <see cref="IVisibleProcessRunner.RunAsync"/>.</summary>
public sealed record VisibleProcessResult(int ExitCode, bool TimedOut = false);
