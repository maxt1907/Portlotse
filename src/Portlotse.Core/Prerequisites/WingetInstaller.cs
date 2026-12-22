using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Processes;

namespace Portlotse.Core.Prerequisites;

/// <summary>
/// <see cref="IWingetInstaller"/> using <c>winget.exe</c> (an app execution alias resolved via PATH).
/// </summary>
public sealed partial class WingetInstaller : IWingetInstaller
{
    /// <summary>winget package identifier of usbipd-win.</summary>
    public const string UsbipdPackageId = "dorssel.usbipd-win";

    /// <summary>File name of winget.</summary>
    public const string ExecutableName = "winget.exe";

    private readonly IProcessRunner _processRunner;
    private readonly IVisibleProcessRunner _visibleRunner;
    private readonly ILogger<WingetInstaller> _logger;

    public WingetInstaller(IProcessRunner processRunner, IVisibleProcessRunner visibleRunner, ILogger<WingetInstaller>? logger = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _visibleRunner = visibleRunner ?? throw new ArgumentNullException(nameof(visibleRunner));
        _logger = logger ?? NullLogger<WingetInstaller>.Instance;
    }

    /// <summary>Timeout of <c>winget --version</c>.</summary>
    public TimeSpan ProbeTimeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>Timeout of the install/upgrade window (includes user interaction and the download).</summary>
    public TimeSpan InstallTimeout { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>Arguments for installing or upgrading usbipd-win.</summary>
    public static IReadOnlyList<string> InstallArguments(bool upgrade) =>
        [upgrade ? "upgrade" : "install", "--exact", "--id", UsbipdPackageId];

    /// <inheritdoc />
    public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            var result = await _processRunner.RunAsync(ExecutableName, ["--version"], ProbeTimeout, cancellationToken).ConfigureAwait(false);
            return result is { TimedOut: false, ExitCode: 0 };
        }
        catch (ProcessStartException ex)
        {
            LogUnavailable(ex);
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<WingetResult> InstallUsbipdAsync(bool upgrade, CancellationToken cancellationToken)
    {
        var arguments = InstallArguments(upgrade);
        VisibleProcessResult result;
        try
        {
            result = await _visibleRunner.RunAsync(ExecutableName, arguments, InstallTimeout, cancellationToken).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            LogUnavailable(ex);
            return new WingetResult(-1, StartFailed: true);
        }

        LogFinished(arguments[0], result.ExitCode, result.TimedOut);
        return new WingetResult(result.ExitCode, TimedOut: result.TimedOut);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "winget is not available")]
    private partial void LogUnavailable(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "winget {Command} usbipd-win finished with exit code {ExitCode} (timed out {TimedOut})")]
    private partial void LogFinished(string command, int exitCode, bool timedOut);
}
