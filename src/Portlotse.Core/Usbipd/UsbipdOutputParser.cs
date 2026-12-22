using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// Parses stdout of <c>usbipd state</c> and <c>usbipd --version</c>.
/// usbipd writes UTF-8 without a BOM and with CRLF line endings (SOURCE.md, "Encoding and line endings"); a BOM, LF,
/// surrounding whitespace and unknown JSON fields are tolerated as well.
/// </summary>
public static partial class UsbipdOutputParser
{
    /// <summary>Parses the JSON written by <c>usbipd state</c>.</summary>
    /// <exception cref="UsbipdException">The output is not valid state JSON (<see cref="UsbipdErrorKind.InvalidOutput"/>).</exception>
    public static IReadOnlyList<UsbDevice> ParseState(string? json)
    {
        var text = Normalize(json);
        if (text.Length == 0)
        {
            throw InvalidOutput("usbipd state returned no output.", json);
        }

        UsbipdStateJson? state;
        try
        {
            state = JsonSerializer.Deserialize(text, UsbipdJsonContext.Default.UsbipdStateJson);
        }
        catch (JsonException ex)
        {
            throw InvalidOutput($"usbipd state returned invalid JSON: {ex.Message}", json, ex);
        }

        if (state is null)
        {
            throw InvalidOutput("usbipd state returned 'null'.", json);
        }

        var devices = new List<UsbDevice>(state.Devices?.Count ?? 0);
        foreach (var raw in state.Devices ?? [])
        {
            // A device without an instance ID has no identity; usbipd never writes one (InstanceId is non-nullable).
            if (raw is null || string.IsNullOrWhiteSpace(raw.InstanceId))
            {
                continue;
            }

            devices.Add(new UsbDevice
            {
                BusId = NullIfEmpty(raw.BusId),
                ClientIPAddress = NullIfEmpty(raw.ClientIPAddress),
                Description = raw.Description ?? string.Empty,
                InstanceId = raw.InstanceId.ToUpperInvariant(),
                IsForced = raw.IsForced ?? false,
                PersistedGuid = Guid.TryParse(raw.PersistedGuid, out var guid) ? guid : null,
                StubInstanceId = NullIfEmpty(raw.StubInstanceId),
            });
        }

        return devices;
    }

    /// <summary>
    /// Parses the output of <c>usbipd --version</c> (e.g. <c>5.3.0+Branch.master.Sha.aa3d…</c>).
    /// Takes the first <c>MAJOR.MINOR[.PATCH]</c> and ignores any prefix, <c>-prerelease</c> and <c>+metadata</c>
    /// (SOURCE.md section 5).
    /// </summary>
    public static bool TryParseVersion(string? output, out Version version)
    {
        version = new Version(0, 0);
        var match = VersionRegex().Match(Normalize(output));
        if (!match.Success)
        {
            return false;
        }

        if (!int.TryParse(match.Groups["major"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var major)
            || !int.TryParse(match.Groups["minor"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var minor))
        {
            return false;
        }

        var patch = 0;
        if (match.Groups["patch"].Success
            && !int.TryParse(match.Groups["patch"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out patch))
        {
            return false;
        }

        version = new Version(major, minor, patch);
        return true;
    }

    /// <summary>Removes a leading BOM and surrounding whitespace.</summary>
    internal static string Normalize(string? text) => (text ?? string.Empty).TrimStart('\uFEFF').Trim();

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static UsbipdException InvalidOutput(string message, string? raw, Exception? inner = null) =>
        new(new UsbipdError(UsbipdErrorKind.InvalidOutput, message, ExitCode: 0, RawOutput: raw ?? string.Empty), inner);

    [GeneratedRegex(@"(?<![0-9.])(?<major>[0-9]{1,6})\.(?<minor>[0-9]{1,6})(?:\.(?<patch>[0-9]{1,6}))?", RegexOptions.CultureInvariant)]
    private static partial Regex VersionRegex();
}
