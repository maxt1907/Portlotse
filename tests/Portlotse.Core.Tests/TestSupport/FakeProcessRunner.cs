using System.Collections.Concurrent;
using System.Text;
using Portlotse.Core.Processes;

namespace Portlotse.Core.Tests.TestSupport;

internal sealed record ProcessCall(string FileName, IReadOnlyList<string> Arguments, TimeSpan Timeout)
{
    /// <summary>Requested output encoding (<c>null</c> = default UTF-8).</summary>
    public Encoding? OutputEncoding { get; init; }
}

/// <summary>Scriptable <see cref="IProcessRunner"/>: the handler decides the result per call.</summary>
internal sealed class FakeProcessRunner : IProcessRunner
{
    private readonly Func<ProcessCall, CancellationToken, Task<ProcessResult>> _handler;

    public FakeProcessRunner(Func<ProcessCall, CancellationToken, Task<ProcessResult>> handler) => _handler = handler;

    public FakeProcessRunner(Func<ProcessCall, ProcessResult> handler)
        : this((call, _) => Task.FromResult(handler(call)))
    {
    }

    public ConcurrentQueue<ProcessCall> Calls { get; } = new();

    public Task<ProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        Encoding? outputEncoding = null)
    {
        var call = new ProcessCall(fileName, arguments.ToArray(), timeout) { OutputEncoding = outputEncoding };
        Calls.Enqueue(call);
        return _handler(call, cancellationToken);
    }

    public static ProcessResult Ok(string stdOut = "", string stdErr = "") => new(0, stdOut, stdErr, TimedOut: false);

    public static ProcessResult Fail(int exitCode, string stdErr) => new(exitCode, string.Empty, stdErr, TimedOut: false);
}

/// <summary>Scriptable <see cref="IElevatedRunner"/>.</summary>
internal sealed class FakeElevatedRunner : IElevatedRunner
{
    private readonly Func<ProcessCall, CancellationToken, Task<ElevatedProcessResult>> _handler;

    public FakeElevatedRunner(Func<ProcessCall, CancellationToken, Task<ElevatedProcessResult>> handler) => _handler = handler;

    public FakeElevatedRunner(Func<ProcessCall, ElevatedProcessResult> handler)
        : this((call, _) => Task.FromResult(handler(call)))
    {
    }

    public ConcurrentQueue<ProcessCall> Calls { get; } = new();

    public Task<ElevatedProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var call = new ProcessCall(fileName, arguments.ToArray(), timeout);
        Calls.Enqueue(call);
        return _handler(call, cancellationToken);
    }
}
