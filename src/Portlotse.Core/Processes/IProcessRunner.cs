using System.Text;

namespace Portlotse.Core.Processes;

/// <summary>
/// Runs an external program without a window and captures its output.
/// </summary>
public interface IProcessRunner
{
    /// <summary>
    /// Starts <paramref name="fileName"/> with <paramref name="arguments"/> and waits for it to exit.
    /// </summary>
    /// <param name="fileName">Executable to run (preferably an absolute path).</param>
    /// <param name="arguments">Arguments, passed individually (never concatenated into one string).</param>
    /// <param name="timeout">Maximum run time. On expiry the process tree is killed and
    /// <see cref="ProcessResult.TimedOut"/> is <c>true</c>.</param>
    /// <param name="cancellationToken">On cancellation the process tree is killed and
    /// <see cref="OperationCanceledException"/> is thrown.</param>
    /// <param name="outputEncoding">Encoding of stdout/stderr; UTF-8 if <c>null</c>.
    /// A byte order mark in the output always takes precedence.</param>
    /// <exception cref="ProcessStartException">The process could not be started.</exception>
    Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Encoding? outputEncoding = null);
}
