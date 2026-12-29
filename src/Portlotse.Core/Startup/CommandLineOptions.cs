using Portlotse.Core.Prerequisites;
using Portlotse.Core.Settings;

namespace Portlotse.Core.Startup;

/// <summary>
/// Command line of Portlotse. Unknown arguments are collected in <see cref="Unknown"/> and otherwise ignored.
/// </summary>
public sealed record CommandLineOptions
{
    private const string ExitArgument = "--EXIT";

    /// <summary><c>--demo</c>: sample devices, no real usbipd/WSL calls.</summary>
    public bool Demo { get; init; }

    /// <summary><c>--minimized</c>: start in the tray.</summary>
    public bool Minimized { get; init; }

    /// <summary><c>--capture &lt;folder&gt;</c>: render screenshots and exit (only with <c>--demo</c>).</summary>
    public string? CaptureFolder { get; init; }

    /// <summary>
    /// <c>--capture-language &lt;language&gt;</c>: capture only this language. Without it, <c>--capture</c> starts one
    /// process per language, because resources are loaded in one language per process.
    /// </summary>
    public AppLanguage? CaptureLanguage { get; init; }

    /// <summary><c>--exit</c>: end the running Portlotse and wait for that (used by the installer).</summary>
    public bool Exit { get; init; }

    /// <summary>
    /// <c>--demo-status &lt;status&gt;</c>: in demo mode, report this prerequisite status (to show the setup page).
    /// </summary>
    public PrerequisiteStatus DemoStatus { get; init; } = PrerequisiteStatus.Ok;

    /// <summary><c>--demo-update</c>: in demo mode, report a new version.</summary>
    public bool DemoUpdate { get; init; }

    /// <summary><c>--demo-wsl-stopped</c>: in demo mode, no WSL distribution is running at first.</summary>
    public bool DemoWslStopped { get; init; }

    /// <summary><c>--verbose</c>: log at debug level.</summary>
    public bool Verbose { get; init; }

    /// <summary>Arguments that were not recognized.</summary>
    public IReadOnlyList<string> Unknown { get; init; } = [];

    /// <summary>Problems with recognized arguments (e.g. a missing value).</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];

    /// <summary>Parses the arguments (without the program name). Option names are case-insensitive.</summary>
    public static CommandLineOptions Parse(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);

        var demo = false;
        var minimized = false;
        var verbose = false;
        var exit = false;
        var demoUpdate = false;
        var demoWslStopped = false;
        string? capture = null;
        AppLanguage? captureLanguage = null;
        var demoStatus = PrerequisiteStatus.Ok;
        var unknown = new List<string>();
        var errors = new List<string>();

        for (var i = 0; i < args.Count; i++)
        {
            var arg = args[i];
            if (IsActivation(arg))
            {
                continue;
            }

            switch (arg.ToUpperInvariant())
            {
                case "--DEMO":
                    demo = true;
                    break;
                case "--MINIMIZED":
                    minimized = true;
                    break;
                case "--VERBOSE":
                    verbose = true;
                    break;
                case ExitArgument:
                    exit = true;
                    break;
                case "--DEMO-UPDATE":
                    demoUpdate = true;
                    break;
                case "--DEMO-WSL-STOPPED":
                    demoWslStopped = true;
                    break;
                case "--CAPTURE":
                    if (TryValue(args, ref i, out var folder))
                    {
                        capture = folder;
                    }
                    else
                    {
                        errors.Add("--capture requires a folder.");
                    }

                    break;
                case "--CAPTURE-LANGUAGE":
                    if (TryValue(args, ref i, out var name)
                        && Enum.TryParse<AppLanguage>(name, ignoreCase: true, out var language)
                        && language is AppLanguage.English or AppLanguage.German)
                    {
                        captureLanguage = language;
                    }
                    else
                    {
                        errors.Add($"--capture-language requires one of: {AppLanguage.English}, {AppLanguage.German}.");
                    }

                    break;
                case "--DEMO-STATUS":
                    if (TryValue(args, ref i, out var value)
                        && Enum.TryParse<PrerequisiteStatus>(value, ignoreCase: true, out var status)
                        && Enum.IsDefined(status))
                    {
                        demoStatus = status;
                    }
                    else
                    {
                        errors.Add($"--demo-status requires one of: {string.Join(", ", Enum.GetNames<PrerequisiteStatus>())}.");
                    }

                    break;
                default:
                    unknown.Add(arg);
                    break;
            }
        }

        if (capture is not null && !demo)
        {
            errors.Add("--capture can only be used together with --demo.");
            capture = null;
        }

        return new CommandLineOptions
        {
            Demo = demo,
            Minimized = minimized,
            Verbose = verbose,
            CaptureFolder = capture,
            CaptureLanguage = captureLanguage,
            Exit = exit,
            DemoStatus = demoStatus,
            DemoUpdate = demoUpdate,
            DemoWslStopped = demoWslStopped,
            Unknown = unknown,
            Errors = errors,
        };
    }

    /// <summary>
    /// Command line for restarting from the open window: the same arguments, but not minimized and not as if a
    /// notification had been clicked.
    /// </summary>
    public static string RestartArguments(IEnumerable<string> args) => string.Join(' ', args
        .Where(a => !string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase) && !IsActivation(a))
        .Select(a => a.Contains(' ', StringComparison.Ordinal) ? $"\"{a}\"" : a));

    /// <summary>Whether another process was started with <c>--exit</c>, judging by its command line.</summary>
    public static bool IsExitRequest(string? commandLine) =>
        commandLine?.Split(' ').Contains(ExitArgument, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Added by Windows when it starts the app because a notification was clicked. The click itself arrives through the
    /// notification API.
    /// </summary>
    private static bool IsActivation(string arg) =>
        arg.StartsWith("----AppNotificationActivated:", StringComparison.OrdinalIgnoreCase)
        || string.Equals(arg, "-Embedding", StringComparison.OrdinalIgnoreCase);

    private static bool TryValue(IReadOnlyList<string> args, ref int index, out string value)
    {
        if (index + 1 < args.Count && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            index++;
            value = args[index];
            return true;
        }

        value = string.Empty;
        return false;
    }
}
