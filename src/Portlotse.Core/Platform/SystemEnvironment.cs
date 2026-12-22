namespace Portlotse.Core.Platform;

/// <summary>
/// <see cref="ISystemEnvironment"/> backed by <see cref="Environment"/> and <see cref="File"/>.
/// The machine and user scopes are read from the registry on Windows, so they reflect changes made after
/// this process started (e.g. a fresh install that extended PATH).
/// </summary>
public sealed class SystemEnvironment : ISystemEnvironment
{
    /// <inheritdoc />
    public string? GetEnvironmentVariable(string name, EnvironmentVariableTarget target = EnvironmentVariableTarget.Process)
    {
        try
        {
            return Environment.GetEnvironmentVariable(name, target);
        }
        catch (Exception ex) when (ex is System.Security.SecurityException or UnauthorizedAccessException or IOException)
        {
            return null;
        }
    }

    /// <inheritdoc />
    public bool FileExists(string path) => File.Exists(path);
}
