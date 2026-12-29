namespace Portlotse.Core.Usbipd;

/// <summary>
/// A failed usbipd invocation.
/// </summary>
/// <param name="Kind">Typed reason, for localized display.</param>
/// <param name="Message">Most relevant raw text (the last error line, or a description), for logging and unknown errors.</param>
/// <param name="ExitCode">Exit code of usbipd, or <c>-1</c> if it did not exit normally.</param>
/// <param name="RawOutput">Complete stderr (or stdout for output errors), for logging.</param>
public sealed record UsbipdError(UsbipdErrorKind Kind, string Message, int ExitCode, string RawOutput)
{
    /// <summary>All recognized usbipd messages in output order, including info and warnings.</summary>
    public IReadOnlyList<UsbipdMessage> Messages { get; init; } = [];
}
