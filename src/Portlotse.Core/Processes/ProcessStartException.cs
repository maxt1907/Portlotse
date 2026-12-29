namespace Portlotse.Core.Processes;

/// <summary>
/// Thrown when an external program cannot be started (e.g. the file does not exist).
/// </summary>
public sealed class ProcessStartException : Exception
{
    public ProcessStartException()
    {
    }

    public ProcessStartException(string message)
        : base(message)
    {
    }

    public ProcessStartException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>The executable that failed to start.</summary>
    public string? FileName { get; init; }
}
