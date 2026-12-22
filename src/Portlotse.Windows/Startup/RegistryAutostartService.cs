using Microsoft.Win32;
using Portlotse.Core.Startup;

namespace Portlotse.Windows.Startup;

/// <summary><see cref="IAutostartService"/> via the <c>Run</c> key of the current user (no administrator rights needed).</summary>
public sealed class RegistryAutostartService(string keyPath = RegistryAutostartService.RunKey) : IAutostartService
{
    public const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    private const string ValueName = "Portlotse";

    /// <inheritdoc />
    public string? GetCommand()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath);
        return key?.GetValue(ValueName) as string;
    }

    /// <inheritdoc />
    public void SetCommand(string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(keyPath);
        key.SetValue(ValueName, command, RegistryValueKind.String);
    }

    /// <inheritdoc />
    public void Remove()
    {
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        key?.DeleteValue(ValueName, throwOnMissingValue: false);
    }
}
