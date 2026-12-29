using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Portlotse.Core.Processes;

/// <summary>
/// <see cref="IProcessRunner"/> based on <see cref="Process"/>: no window, redirected output,
/// asynchronous reads, and the whole process tree is killed on timeout or cancellation.
/// </summary>
public sealed partial class ProcessRunner : IProcessRunner
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

    private readonly ILogger<ProcessRunner> _logger;

    public ProcessRunner(ILogger<ProcessRunner>? logger = null)
    {
        _logger = logger ?? NullLogger<ProcessRunner>.Instance;
    }

    /// <inheritdoc />
    public async Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Encoding? outputEncoding = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
        ArgumentNullException.ThrowIfNull(arguments);
        cancellationToken.ThrowIfCancellationRequested();

        var encoding = outputEncoding ?? Utf8NoBom;
        var startInfo = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = encoding,
            StandardErrorEncoding = encoding,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            process.Start();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            throw new ProcessStartException($"Failed to start '{fileName}': {ex.Message}", ex) { FileName = fileName };
        }

        LogStarted(fileName, arguments, process.Id);

        // Nothing is ever written to stdin; closing it prevents programs from waiting for input.
        process.StandardInput.Close();

        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        // The reads use CancellationToken.None: once the process is killed its pipes close and the reads complete.
        var stdOutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stdErrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        try
        {
            await process.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Kill(process);
            var (partialOut, partialErr) = await DrainAsync(stdOutTask, stdErrTask).ConfigureAwait(false);

            if (cancellationToken.IsCancellationRequested)
            {
                LogCanceled(fileName, process.Id);
                throw;
            }

            LogTimedOut(fileName, process.Id, timeout);
            return new ProcessResult(-1, partialOut, partialErr, TimedOut: true);
        }

        var stdOut = await stdOutTask.ConfigureAwait(false);
        var stdErr = await stdErrTask.ConfigureAwait(false);
        LogExited(fileName, process.Id, process.ExitCode);
        return new ProcessResult(process.ExitCode, stdOut, stdErr, TimedOut: false);
    }

    private void Kill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process exited on its own in the meantime, or cannot be killed; nothing else to do.
            LogKillFailed(ex, process.Id);
        }
    }

    private static async Task<(string StdOut, string StdErr)> DrainAsync(Task<string> stdOutTask, Task<string> stdErrTask)
    {
        // Grandchildren that survived the kill could keep the pipes open; do not wait forever for them.
        var all = Task.WhenAll(stdOutTask, stdErrTask);
        var finished = await Task.WhenAny(all, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        if (finished != all)
        {
            return (string.Empty, string.Empty);
        }

        try
        {
            return (await stdOutTask.ConfigureAwait(false), await stdErrTask.ConfigureAwait(false));
        }
        catch (IOException)
        {
            return (string.Empty, string.Empty);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Started {FileName} {Arguments} (pid {ProcessId})")]
    private partial void LogStarted(string fileName, IReadOnlyList<string> arguments, int processId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "{FileName} (pid {ProcessId}) exited with code {ExitCode}")]
    private partial void LogExited(string fileName, int processId, int exitCode);

    [LoggerMessage(Level = LogLevel.Warning, Message = "{FileName} (pid {ProcessId}) timed out after {Timeout} and was killed")]
    private partial void LogTimedOut(string fileName, int processId, TimeSpan timeout);

    [LoggerMessage(Level = LogLevel.Information, Message = "{FileName} (pid {ProcessId}) was canceled and killed")]
    private partial void LogCanceled(string fileName, int processId);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Killing pid {ProcessId} failed")]
    private partial void LogKillFailed(Exception exception, int processId);
}
