using Portlotse.Core.Platform;

namespace Portlotse.Core.Prerequisites;

/// <summary>
/// Finds usbipd.exe: first in the default install folder (<c>%ProgramW6432%\usbipd-win</c>), then in PATH.
/// PATH is read from the process, machine and user scopes, because the PATH of the running process is stale
/// after usbipd-win was installed while Portlotse was running.
/// </summary>
public sealed class UsbipdLocator
{
    /// <summary>File name of the usbipd executable.</summary>
    public const string ExecutableName = "usbipd.exe";

    /// <summary>Install folder below <c>Program Files</c>.</summary>
    public const string InstallFolderName = "usbipd-win";

    private static readonly EnvironmentVariableTarget[] PathScopes =
    [
        EnvironmentVariableTarget.Process,
        EnvironmentVariableTarget.Machine,
        EnvironmentVariableTarget.User,
    ];

    private readonly ISystemEnvironment _environment;

    public UsbipdLocator(ISystemEnvironment environment)
    {
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
    }

    /// <summary>Returns the absolute path of usbipd.exe, or <c>null</c> if it is not installed.</summary>
    public string? Locate()
    {
        foreach (var candidate in Candidates())
        {
            if (_environment.FileExists(candidate))
            {
                return candidate;
            }
        }

        return null;
    }

    /// <summary>All paths that are probed, in order (without duplicates).</summary>
    public IEnumerable<string> Candidates()
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // %ProgramW6432% is the 64-bit Program Files folder even for 32-bit processes; %ProgramFiles% is the fallback.
        foreach (var variable in (string[])["ProgramW6432", "ProgramFiles"])
        {
            var programFiles = _environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(programFiles))
            {
                var path = WindowsPath.Join(WindowsPath.Join(programFiles, InstallFolderName), ExecutableName);
                if (seen.Add(path))
                {
                    yield return path;
                }
            }
        }

        foreach (var scope in PathScopes)
        {
            foreach (var directory in WindowsPath.SplitPathList(_environment.GetEnvironmentVariable("PATH", scope)))
            {
                var path = WindowsPath.Join(ExpandKnownVariables(directory), ExecutableName);
                if (seen.Add(path))
                {
                    yield return path;
                }
            }
        }
    }

    /// <summary>Expands <c>%NAME%</c> references (registry PATH values may be unexpanded); unknown ones stay as they are.</summary>
    private string ExpandKnownVariables(string value)
    {
        if (!value.Contains('%', StringComparison.Ordinal))
        {
            return value;
        }

        var parts = value.Split('%');

        // An even number of '%' gives an odd number of parts; odd indices are variable names.
        if (parts.Length % 2 == 0)
        {
            return value;
        }

        var result = new System.Text.StringBuilder(parts[0]);
        for (var i = 1; i < parts.Length; i += 2)
        {
            var expanded = parts[i].Length > 0 ? _environment.GetEnvironmentVariable(parts[i]) : null;
            result.Append(expanded ?? "%" + parts[i] + "%");
            result.Append(parts[i + 1]);
        }

        return result.ToString();
    }
}
