using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// USB vendor and product ID. Formatted like usbipd does: lower-case <c>vvvv:pppp</c>.
/// </summary>
public readonly partial record struct VidPid(ushort Vid, ushort Pid)
{
    /// <inheritdoc />
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Vid:x4}:{Pid:x4}");

    /// <summary>Parses <c>vvvv:pppp</c> (exactly four hex digits each, case-insensitive).</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, out VidPid result)
    {
        result = default;
        if (text is null)
        {
            return false;
        }

        var match = VidPidRegex().Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        result = new VidPid(ParseHex(match.Groups[1].Value), ParseHex(match.Groups[2].Value));
        return true;
    }

    /// <summary>
    /// Extracts VID and PID from a PnP instance ID such as <c>USB\VID_0483&amp;PID_3748\SERIAL</c>
    /// (same pattern as usbipd's <c>VidPid.FromHardwareOrInstanceId</c>).
    /// </summary>
    public static bool TryParseInstanceId([NotNullWhen(true)] string? instanceId, out VidPid result)
    {
        result = default;
        if (instanceId is null)
        {
            return false;
        }

        var match = InstanceIdRegex().Match(instanceId);
        if (!match.Success)
        {
            return false;
        }

        result = new VidPid(ParseHex(match.Groups[1].Value), ParseHex(match.Groups[2].Value));
        return true;
    }

    private static ushort ParseHex(string value) => ushort.Parse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);

    [GeneratedRegex("^([0-9a-fA-F]{4}):([0-9a-fA-F]{4})$", RegexOptions.CultureInvariant)]
    private static partial Regex VidPidRegex();

    [GeneratedRegex("VID_([0-9a-fA-F]{4})&PID_([0-9a-fA-F]{4})([^0-9a-fA-F]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InstanceIdRegex();
}
