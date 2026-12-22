using Portlotse.Core.Startup;

namespace Portlotse.Core.Demo;

/// <summary><see cref="IAutostartService"/> for demo mode: remembers the entry in memory only.</summary>
public sealed class DemoAutostartService : IAutostartService
{
    private string? _command;

    /// <inheritdoc />
    public string? GetCommand() => _command;

    /// <inheritdoc />
    public void SetCommand(string command) => _command = command;

    /// <inheritdoc />
    public void Remove() => _command = null;
}
