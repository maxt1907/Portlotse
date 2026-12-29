namespace Portlotse.Core.Processes;

/// <summary>
/// Outcome of a process started by <see cref="IProcessRunner"/>.
/// </summary>
/// <param name="ExitCode">Exit code of the process; <c>-1</c> if it was killed after a timeout.</param>
/// <param name="StdOut">Complete standard output.</param>
/// <param name="StdErr">Complete standard error.</param>
/// <param name="TimedOut"><c>true</c> if the process exceeded its timeout and was killed.</param>
public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, bool TimedOut);
