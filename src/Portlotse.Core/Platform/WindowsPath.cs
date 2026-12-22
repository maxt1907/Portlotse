namespace Portlotse.Core.Platform;

/// <summary>
/// Windows path helpers that behave the same on every OS (so they can be tested on Linux).
/// </summary>
public static class WindowsPath
{
    /// <summary>Separator of entries in the Windows <c>PATH</c> variable.</summary>
    public const char PathListSeparator = ';';

    /// <summary>Joins a directory and a file name with a backslash.</summary>
    public static string Join(string directory, string fileName)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(fileName);
        return directory.TrimEnd('\\', '/') + "\\" + fileName;
    }

    /// <summary>
    /// Splits a Windows <c>PATH</c> value into directories: trims whitespace and surrounding quotes,
    /// skips empty entries.
    /// </summary>
    public static IEnumerable<string> SplitPathList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            yield break;
        }

        foreach (var entry in value.Split(PathListSeparator))
        {
            var directory = entry.Trim().Trim('"').Trim();
            if (directory.Length > 0)
            {
                yield return directory;
            }
        }
    }

    /// <summary>
    /// Path of a program in <c>%SystemRoot%\System32</c>, or just <paramref name="fileName"/> (resolved via PATH)
    /// if <c>SystemRoot</c> is unset or the file does not exist there.
    /// </summary>
    public static string System32(ISystemEnvironment environment, string fileName)
    {
        ArgumentNullException.ThrowIfNull(environment);
        var systemRoot = environment.GetEnvironmentVariable("SystemRoot");
        if (!string.IsNullOrWhiteSpace(systemRoot))
        {
            var path = Join(Join(systemRoot, "System32"), fileName);
            if (environment.FileExists(path))
            {
                return path;
            }
        }

        return fileName;
    }
}
