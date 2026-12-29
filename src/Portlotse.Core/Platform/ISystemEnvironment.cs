namespace Portlotse.Core.Platform;

/// <summary>
/// Environment variables and file existence checks, abstracted so path resolution is testable.
/// </summary>
public interface ISystemEnvironment
{
    /// <summary>Reads an environment variable of the given scope; <c>null</c> if unset (or the scope is unsupported).</summary>
    string? GetEnvironmentVariable(string name, EnvironmentVariableTarget target = EnvironmentVariableTarget.Process);

    /// <summary>Whether a file exists at <paramref name="path"/>.</summary>
    bool FileExists(string path);
}
