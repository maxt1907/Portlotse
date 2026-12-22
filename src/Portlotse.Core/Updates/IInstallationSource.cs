namespace Portlotse.Core.Updates;

/// <summary>Knows where the installer has put Portlotse.</summary>
public interface IInstallationSource
{
    /// <summary>The folder Portlotse is installed in, or <c>null</c> if the installer was not used.</summary>
    /// <remarks>Can throw <see cref="IOException"/>, <see cref="UnauthorizedAccessException"/> or
    /// <see cref="System.Security.SecurityException"/>.</remarks>
    string? GetInstallFolder();
}
