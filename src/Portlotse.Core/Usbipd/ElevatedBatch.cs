namespace Portlotse.Core.Usbipd;

/// <summary>
/// Command line that runs <c>usbipd unbind --guid</c> for several devices in one elevated <c>cmd.exe</c>: usbipd takes
/// only one GUID per call (SOURCE.md, section 2), and every elevated process costs a UAC prompt.
/// </summary>
internal static class ElevatedBatch
{
    /// <summary>cmd.exe accepts 8191 characters; a GUID takes 37.</summary>
    public const int MaximumCount = 150;

    /// <summary>
    /// Arguments for cmd.exe: <c>/d /c for %g in (GUID GUID …) do "C:\…\usbipd.exe" unbind --guid %g</c>.
    /// </summary>
    /// <remarks>
    /// The command must not begin with a quoted path: cmd.exe would strip the first and last quote (<c>cmd /?</c>).
    /// </remarks>
    public static string[] UnbindArguments(string usbipdPath, IReadOnlyList<Guid> guids)
    {
        var list = guids.Select(g => g.ToString("D")).ToArray();
        list[0] = "(" + list[0];
        list[^1] += ")";
        return ["/d", "/c", "for", "%g", "in", .. list, "do", usbipdPath, "unbind", "--guid", "%g"];
    }

    /// <summary>
    /// Whether cmd.exe takes the path literally. Unusual paths are not worth escaping; they are run one by one.
    /// </summary>
    public static bool IsSafePath(string path) =>
        path.All(c => char.IsAsciiLetterOrDigit(c) || c is ' ' or '\\' or ':' or '.' or '_' or '-' or '(' or ')')
        && (path.Contains(' ', StringComparison.Ordinal) || !path.Contains('(', StringComparison.Ordinal))
        && (path.Contains(' ', StringComparison.Ordinal) || !path.Contains(')', StringComparison.Ordinal));
}
