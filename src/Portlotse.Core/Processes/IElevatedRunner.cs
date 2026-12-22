namespace Portlotse.Core.Processes;

/// <summary>
/// Runs a program with administrator rights (on Windows: <c>ShellExecute</c> with verb <c>runas</c>).
/// Output cannot be captured in that mode; only the exit code is available.
/// </summary>
public interface IElevatedRunner
{
    /// <summary>
    /// Starts <paramref name="fileName"/> elevated and waits for it to exit.
    /// </summary>
    /// <param name="timeout">Maximum run time including the time the user needs for the UAC prompt.</param>
    /// <param name="cancellationToken">On cancellation <see cref="OperationCanceledException"/> is thrown.</param>
    /// <exception cref="ProcessStartException">The process could not be started for a reason other than a declined prompt.</exception>
    Task<ElevatedProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken);
}

/// <summary>
/// Outcome of an elevated process.
/// </summary>
/// <param name="ExitCode">Exit code; only meaningful if neither <paramref name="Declined"/> nor <paramref name="TimedOut"/>.</param>
/// <param name="Declined">The user declined the elevation (UAC) prompt; the process never started.</param>
/// <param name="TimedOut">The process exceeded its timeout.</param>
public sealed record ElevatedProcessResult(int ExitCode, bool Declined = false, bool TimedOut = false)
{
    public static ElevatedProcessResult UserDeclined { get; } = new(-1, Declined: true);
}
