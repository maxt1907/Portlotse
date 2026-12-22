using System.Text.RegularExpressions;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// Helpers for usbipd bus IDs (<c>&lt;bus&gt;-&lt;port&gt;</c>, both 1..99 without leading zeros).
/// </summary>
public static partial class BusId
{
    /// <summary>Literal value usbipd reports for devices behind a hub it cannot handle.</summary>
    public const string IncompatibleHub = "IncompatibleHub";

    /// <summary>Whether <paramref name="busId"/> can be passed to <c>--busid</c>.</summary>
    public static bool IsValid(string? busId) => busId is not null && BusIdRegex().IsMatch(busId);

    /// <summary>Throws if <paramref name="busId"/> cannot be passed to <c>--busid</c>.</summary>
    public static void ThrowIfInvalid(string? busId, string paramName = "busId")
    {
        if (!IsValid(busId))
        {
            throw new ArgumentException($"'{busId}' is not a valid usbipd bus ID.", paramName);
        }
    }

    [GeneratedRegex("^[1-9][0-9]?-[1-9][0-9]?$", RegexOptions.CultureInvariant)]
    private static partial Regex BusIdRegex();
}
