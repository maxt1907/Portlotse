using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Processes;

namespace Portlotse.Windows.Processes;

/// <summary>
/// <see cref="IElevatedRunner"/> via <c>ShellExecuteEx</c> with verb <c>runas</c> (one UAC prompt per call).
/// The process window is hidden; output cannot be captured, only the exit code.
/// </summary>
public sealed partial class ElevatedRunner : IElevatedRunner
{
    /// <summary>ERROR_CANCELLED: the user declined the UAC prompt.</summary>
    private const int ErrorCancelled = 1223;

    private readonly ILogger<ElevatedRunner> _logger;

    public ElevatedRunner(ILogger<ElevatedRunner>? logger = null)
    {
        _logger = logger ?? NullLogger<ElevatedRunner>.Instance;
    }

    /// <inheritdoc />
    public async Task<ElevatedProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process;
        try
        {
            // ShellExecuteEx blocks until the user answers the UAC prompt: keep it off the calling (UI) thread.
            process = await Task.Run(() => Process.Start(startInfo), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            LogDeclined(fileName);
            return ElevatedProcessResult.UserDeclined;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            throw new ProcessStartException($"Failed to start '{fileName}' elevated: {ex.Message}", ex) { FileName = fileName };
        }

        if (process is null)
        {
            throw new ProcessStartException($"Failed to start '{fileName}' elevated.") { FileName = fileName };
        }

        using (process)
        {
            LogStarted(fileName, arguments, process.Id);
            using var timeoutCts = new CancellationTokenSource(timeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);
            try
            {
                await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                LogTimedOut(fileName, process.Id, timeout);
                return new ElevatedProcessResult(-1, TimedOut: true);
            }

            LogExited(fileName, process.Id, process.ExitCode);
            return new ElevatedProcessResult(process.ExitCode);
        }
    }

    private void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // Already exited, or an elevated process this unelevated app may not terminate.
            LogKillFailed(ex, process.Id);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Started {FileName} {Arguments} elevated (pid {ProcessId})")]
    private partial void LogStarted(string fileName, IReadOnlyList<string> arguments, int processId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Elevated {FileName} (pid {ProcessId}) exited with code {ExitCode}")]
    private partial void LogExited(string fileName, int processId, int exitCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "Elevation prompt for {FileName} was declined")]
    private partial void LogDeclined(string fileName);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Elevated {FileName} (pid {ProcessId}) timed out after {Timeout}")]
    private partial void LogTimedOut(string fileName, int processId, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Killing elevated pid {ProcessId} failed")]
    private partial void LogKillFailed(Exception exception, int processId);
}
