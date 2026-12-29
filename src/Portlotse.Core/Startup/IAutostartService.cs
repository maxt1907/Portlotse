namespace Portlotse.Core.Startup;

/// <summary>The command Windows runs when the user signs in.</summary>
/// <remarks>All methods can throw <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/> or
/// <see cref="System.Security.SecurityException"/>.</remarks>
public interface IAutostartService
{
    /// <summary>The registered command line, or <c>null</c> if the app does not start with Windows.</summary>
    string? GetCommand();

    void SetCommand(string command);

    void Remove();
}
