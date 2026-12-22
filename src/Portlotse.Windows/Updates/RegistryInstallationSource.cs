using Microsoft.Win32;
using Portlotse.Core.Updates;

namespace Portlotse.Windows.Updates;

/// <summary><see cref="IInstallationSource"/> via the entry in "Installed apps" that Inno Setup creates.</summary>
public sealed class RegistryInstallationSource(string keyPath = RegistryInstallationSource.UninstallKey) : IInstallationSource
{
    /// <summary>The <c>AppId</c> of <c>installer/Portlotse.iss</c>, for the current user.</summary>
    public const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\{8D1F6C52-3B7E-4E0B-9C55-6A2B8F4D7E13}_is1";

    /// <inheritdoc />
    public string? GetInstallFolder()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue("InstallLocation") as string;
    }
}
