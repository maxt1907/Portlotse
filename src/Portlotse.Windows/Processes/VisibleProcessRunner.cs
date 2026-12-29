using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Processes;

namespace Portlotse.Windows.Processes;

/// <summary>
/// <see cref="IVisibleProcessRunner"/>: starts the program via the shell in its own console window.
/// </summary>
public sealed partial class VisibleProcessRunner : IVisibleProcessRunner
{
    private readonly ILogger<VisibleProcessRunner> _logger;

    public VisibleProcessRunner(ILogger<VisibleProcessRunner>? logger = null)
    {
        _logger = logger ?? NullLogger<VisibleProcessRunner>.Instance;
    }

    /// <inheritdoc />
    public async Task<VisibleProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = true,
            WindowStyle = ProcessWindowStyle.Normal,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process;
        try
        {
            process = await Task.Run(() => Process.Start(startInfo), CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            throw new ProcessStartException($"Failed to start '{fileName}': {ex.Message}", ex) { FileName = fileName };
        }

        if (process is null)
        {
            throw new ProcessStartException($"Failed to start '{fileName}'.") { FileName = fileName };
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
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    LogKillFailed(ex, process.Id);
                }

                if (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                return new VisibleProcessResult(-1, TimedOut: true);
            }

            LogExited(fileName, process.Id, process.ExitCode);
            return new VisibleProcessResult(process.ExitCode);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Started {FileName} {Arguments} in a window (pid {ProcessId})")]
    private partial void LogStarted(string fileName, IReadOnlyList<string> arguments, int processId);

    [LoggerMessage(Level = LogLevel.Information, Message = "{FileName} (pid {ProcessId}) exited with code {ExitCode}")]
    private partial void LogExited(string fileName, int processId, int exitCode);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Killing pid {ProcessId} failed")]
    private partial void LogKillFailed(Exception exception, int processId);
}
