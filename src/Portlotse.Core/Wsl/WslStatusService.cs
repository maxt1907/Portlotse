using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Platform;
using Portlotse.Core.Processes;

namespace Portlotse.Core.Wsl;

/// <summary>
/// <see cref="IWslStatusService"/> based on <c>wsl.exe</c>. Only exit codes and the distribution names are
/// evaluated: the text of <c>wsl --status</c> is localized and not machine-readable. The only exception is the version
/// column of <c>wsl --list --verbose</c>, which tells WSL 1 and WSL 2 apart.
/// <c>wsl.exe</c> writes UTF-16LE, which is decoded accordingly.
/// </summary>
public sealed partial class WslStatusService : IWslStatusService
{
    private readonly IProcessRunner _processRunner;
    private readonly ISystemEnvironment _environment;
    private readonly ILogger<WslStatusService> _logger;

    public WslStatusService(IProcessRunner processRunner, ISystemEnvironment environment, ILogger<WslStatusService>? logger = null)
    {
        _processRunner = processRunner ?? throw new ArgumentNullException(nameof(processRunner));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        _logger = logger ?? NullLogger<WslStatusService>.Instance;
    }

    /// <summary>Timeout of each <c>wsl.exe</c> call.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(15);

    /// <inheritdoc />
    public async Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var wsl = WindowsPath.System32(_environment, "wsl.exe");

        if (!_environment.FileExists(wsl))
        {
            LogMissing(wsl);
            return WslStatus.NotInstalled;
        }

        var status = await TryRunAsync(wsl, ["--status"], cancellationToken).ConfigureAwait(false);
        if (status is null || status.TimedOut || status.ExitCode != 0)
        {
            LogNotInstalled(status?.ExitCode, status?.TimedOut ?? false);
            return WslStatus.NotInstalled;
        }

        var installed = await ListDistributionsAsync(wsl, ["--list", "--quiet"], cancellationToken).ConfigureAwait(false);
        var running = await ListDistributionsAsync(wsl, ["--list", "--running", "--quiet"], cancellationToken).ConfigureAwait(false);
        if (running.Count > 0)
        {
            var verbose = await TryRunAsync(wsl, ["--list", "--running", "--verbose"], cancellationToken).ConfigureAwait(false);
            var wsl1 = verbose is { TimedOut: false, ExitCode: 0 } ? ParseWsl1Distributions(verbose.StdOut) : [];
            running = running.Where(name => !wsl1.Contains(name, StringComparer.OrdinalIgnoreCase)).ToArray();
        }

        return new WslStatus(true, installed, running);
    }

    // With --quiet, wsl.exe exits with 0 and prints nothing if there is no matching distribution
    // (microsoft/WSL, src/windows/common/WslClient.cpp). A failed call counts as "none".
    private async Task<IReadOnlyList<string>> ListDistributionsAsync(string wsl, string[] arguments, CancellationToken cancellationToken)
    {
        var result = await TryRunAsync(wsl, arguments, cancellationToken).ConfigureAwait(false);
        return result is { TimedOut: false, ExitCode: 0 } ? ParseDistributionList(result.StdOut) : [];
    }

    /// <summary>Parses the output of <c>wsl --list --quiet</c>: one distribution name per line.</summary>
    public static IReadOnlyList<string> ParseDistributionList(string? output)
    {
        if (string.IsNullOrEmpty(output))
        {
            return [];
        }

        return output
            .Replace("\0", string.Empty, StringComparison.Ordinal)
            .TrimStart('\uFEFF')
            .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Returns the WSL 1 distributions in the output of <c>wsl --list --verbose</c>: a header, then per line an optional
    /// <c>*</c> (default distribution), name, state and version. Anything unexpected is ignored, so a distribution
    /// counts as WSL 2 in case of doubt.
    /// </summary>
    public static IReadOnlyList<string> ParseWsl1Distributions(string? output) =>
        ParseDistributionList(output)
            .Select(line => line.TrimStart('*').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            .Where(columns => columns.Length >= 3 && columns[^1] == "1")
            .Select(columns => columns[0])
            .ToArray();

    private async Task<ProcessResult?> TryRunAsync(string wsl, string[] arguments, CancellationToken cancellationToken)
    {
        try
        {
            return await _processRunner.RunAsync(wsl, arguments, Timeout, cancellationToken, Encoding.Unicode).ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            LogStartFailed(ex, wsl);
            return null;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "WSL not available (exit code {ExitCode}, timed out {TimedOut})")]
    private partial void LogNotInstalled(int? exitCode, bool timedOut);

    [LoggerMessage(Level = LogLevel.Information, Message = "WSL not available: {Path} does not exist")]
    private partial void LogMissing(string path);

    [LoggerMessage(Level = LogLevel.Information, Message = "Could not start {Path}")]
    private partial void LogStartFailed(Exception exception, string path);
}
