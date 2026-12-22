namespace Portlotse.Core.Processes;

/// <summary>Starts processes that run until they are disposed.</summary>
public interface IHeldProcessStarter
{
    /// <summary>
    /// Starts a hidden process whose standard input stays open. A program that reads it to the end also exits when
    /// Portlotse crashes, because Windows then closes the pipe.
    /// </summary>
    /// <exception cref="ProcessStartException">The process could not be started.</exception>
    IHeldProcess Start(string fileName, IReadOnlyList<string> arguments);
}

/// <summary>A running process; disposing it closes its standard input.</summary>
public interface IHeldProcess : IDisposable
{
    bool HasExited { get; }
}
