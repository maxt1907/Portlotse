using System.Text.RegularExpressions;

namespace Portlotse.Core.Usbipd;

/// <summary>
/// Maps usbipd stderr and exit codes to <see cref="UsbipdError"/>.
/// </summary>
/// <remarks>
/// Tolerant by design (SOURCE.md open questions 1 and 3): accepts any <c>&lt;name&gt;: </c> prefix
/// (e.g. <c>usbipd</c> or <c>usbipd.exe</c>), CRLF or LF, a leading BOM, and lines without a prefix
/// (System.CommandLine parse errors). usbipd runs with invariant globalization, so its texts are English.
/// </remarks>
public static partial class UsbipdErrorParser
{
    /// <summary>usbipd exit codes (Usbipd/ExitCode.cs).</summary>
    public static class ExitCodes
    {
        public const int Success = 0;
        public const int Failure = 1;
        public const int ParseError = 2;
        public const int AccessDenied = 3;
        public const int Canceled = 4;
    }

    private static readonly (Regex Pattern, UsbipdErrorKind Kind)[] ErrorPatterns =
    [
        (ErrorRegex("^There is no device with (busid|guid) "), UsbipdErrorKind.DeviceNotFound),
        (ErrorRegex("^No devices found with hardware-id "), UsbipdErrorKind.DeviceNotFound),
        (ErrorRegex("^Multiple devices with hardware-id "), UsbipdErrorKind.MultipleDevicesFound),
        (ErrorRegex("^Manipulating the USBIP stub devices is not supported"), UsbipdErrorKind.StubDevice),
        (ErrorRegex("^Access denied"), UsbipdErrorKind.AccessDenied),
        (ErrorRegex("^Device is not shared"), UsbipdErrorKind.DeviceNotShared),
        (ErrorRegex("^Device with busid '[^']*' is already attached"), UsbipdErrorKind.DeviceAlreadyAttached),
        (ErrorRegex("^Failed to detach "), UsbipdErrorKind.DetachFailed),
        (ErrorRegex("^The service is currently not running"), UsbipdErrorKind.ServiceNotRunning),
        (ErrorRegex("VBoxUsbMon"), UsbipdErrorKind.DriverProblem),
        (ErrorRegex("^WSL support was not installed"), UsbipdErrorKind.WslSupportNotInstalled),
        (ErrorRegex("^Option '--wsl' requires that this software is installed on a local drive"), UsbipdErrorKind.WslSupportNotInstalled),
        (ErrorRegex("^Windows Subsystem for Linux version 2 is not available"), UsbipdErrorKind.WslNotAvailable),
        (ErrorRegex("^The WSL distribution '[^']*' does not exist"), UsbipdErrorKind.NoWslDistribution),
        (ErrorRegex("^There are no WSL distributions installed"), UsbipdErrorKind.NoWslDistribution),
        (ErrorRegex("^The selected WSL distribution is using (unsupported )?WSL"), UsbipdErrorKind.NoWsl2Distribution),
        (ErrorRegex("^This program only works with WSL 2 distributions"), UsbipdErrorKind.NoWsl2Distribution),
        (ErrorRegex("^The selected WSL distribution is not running"), UsbipdErrorKind.WslNotRunning),
        (ErrorRegex("^There is no WSL 2 distribution running"), UsbipdErrorKind.WslNotRunning),
        (ErrorRegex("^WSL kernel is not USBIP capable"), UsbipdErrorKind.WslKernelNotCapable),
        (ErrorRegex("^The 'modprobe' command is unavailable"), UsbipdErrorKind.WslKernelNotCapable),
        (ErrorRegex("^Loading vhci_hcd failed"), UsbipdErrorKind.WslKernelNotCapable),
        (ErrorRegex("^Mounting '.*' within WSL failed"), UsbipdErrorKind.WslSetupFailed),
        (ErrorRegex("^Unable to run 'usbip' client tool"), UsbipdErrorKind.WslSetupFailed),
        (ErrorRegex("^Networking mode '[^']*' is not supported"), UsbipdErrorKind.WslSetupFailed),
        (ErrorRegex("^Unable to determine host address"), UsbipdErrorKind.WslSetupFailed),
        (ErrorRegex("^Failed to attach "), UsbipdErrorKind.AttachFailed),
        (ErrorRegex("^The 'wsl' subcommand has been removed"), UsbipdErrorKind.InvalidArguments),
    ];

    /// <summary>Splits stderr into usbipd messages; lines without a recognized prefix are skipped.</summary>
    public static IReadOnlyList<UsbipdMessage> ParseMessages(string? stderr)
    {
        var messages = new List<UsbipdMessage>();
        foreach (var line in SplitLines(stderr))
        {
            var match = MessageRegex().Match(line);
            if (!match.Success)
            {
                continue;
            }

            var level = match.Groups["level"].Value.ToUpperInvariant() switch
            {
                "ERROR" => UsbipdMessageLevel.Error,
                "WARNING" => UsbipdMessageLevel.Warning,
                _ => UsbipdMessageLevel.Info,
            };
            messages.Add(new UsbipdMessage(level, match.Groups["text"].Value.Trim()));
        }

        return messages;
    }

    /// <summary>
    /// Interprets the result of a usbipd command. Returns <c>null</c> on success (exit code 0); "already shared",
    /// "already not attached" etc. are reported by usbipd as info with exit code 0 and therefore count as success.
    /// </summary>
    public static UsbipdError? Parse(int exitCode, string? stderr)
    {
        if (exitCode == ExitCodes.Success)
        {
            return null;
        }

        var raw = stderr ?? string.Empty;
        var messages = ParseMessages(raw);
        var lastError = messages.LastOrDefault(m => m.Level == UsbipdMessageLevel.Error);

        var kind = exitCode switch
        {
            ExitCodes.AccessDenied => UsbipdErrorKind.AccessDenied,
            ExitCodes.Canceled => UsbipdErrorKind.Canceled,
            ExitCodes.ParseError => UsbipdErrorKind.InvalidArguments,
            _ => Classify(messages),
        };

        var message = lastError?.Text
            ?? FirstNonEmptyLine(raw)
            ?? $"usbipd exited with code {exitCode}.";

        return new UsbipdError(kind, message, exitCode, raw) { Messages = messages };
    }

    /// <summary>
    /// Error for a process whose output is not available (elevated runs): exit code only.
    /// </summary>
    public static UsbipdError? FromExitCode(int exitCode) => exitCode switch
    {
        ExitCodes.Success => null,
        ExitCodes.AccessDenied => new UsbipdError(UsbipdErrorKind.AccessDenied, "Access denied.", exitCode, string.Empty),
        ExitCodes.Canceled => new UsbipdError(UsbipdErrorKind.Canceled, "Canceled.", exitCode, string.Empty),
        ExitCodes.ParseError => new UsbipdError(UsbipdErrorKind.InvalidArguments, "Invalid arguments.", exitCode, string.Empty),
        _ => new UsbipdError(UsbipdErrorKind.Unknown, $"usbipd exited with code {exitCode}.", exitCode, string.Empty),
    };

    private static UsbipdErrorKind Classify(IReadOnlyList<UsbipdMessage> messages)
    {
        var kind = UsbipdErrorKind.Unknown;
        foreach (var message in messages.Where(m => m.Level == UsbipdMessageLevel.Error))
        {
            foreach (var (pattern, candidate) in ErrorPatterns)
            {
                if (pattern.IsMatch(message.Text))
                {
                    kind = candidate;
                    break;
                }
            }
        }

        // The generic "Failed to attach" is preceded by a warning that names the actual cause.
        if (kind == UsbipdErrorKind.AttachFailed)
        {
            var warnings = messages.Where(m => m.Level == UsbipdMessageLevel.Warning).ToList();

            // "Device busy" comes from the usbip tool itself and is more specific than the firewall heuristics.
            if (warnings.Exists(w => DeviceBusyWarningRegex().IsMatch(w.Text)))
            {
                return UsbipdErrorKind.DeviceBusy;
            }

            if (warnings.Exists(w => FirewallWarningRegex().IsMatch(w.Text)))
            {
                return UsbipdErrorKind.FirewallBlocked;
            }
        }

        return kind;
    }

    private static IEnumerable<string> SplitLines(string? text) =>
        UsbipdOutputParser.Normalize(text)
            .Split('\n')
            .Select(l => l.TrimEnd('\r').TrimStart('\uFEFF'))
            .Where(l => l.Length > 0);

    private static string? FirstNonEmptyLine(string text) =>
        SplitLines(text).Select(l => l.Trim()).FirstOrDefault(l => l.Length > 0);

    private static Regex ErrorRegex(string pattern) =>
        new(pattern, RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    // "<name>: <level>: <text>". The name is the process friendly name, which never contains ':'.
    [GeneratedRegex(@"^\s*(?<name>[^:\r\n]{1,64}):\s*(?<level>error|warning|info):\s?(?<text>.*)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex MessageRegex();

    [GeneratedRegex("firewall|blocks (all )?incoming connections", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FirewallWarningRegex();

    [GeneratedRegex("appears to be used by Windows", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex DeviceBusyWarningRegex();
}
