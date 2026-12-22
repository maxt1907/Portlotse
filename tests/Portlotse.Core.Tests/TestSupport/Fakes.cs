using System.Collections.Concurrent;
using Portlotse.Core.Platform;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Processes;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Wsl;

namespace Portlotse.Core.Tests.TestSupport;

/// <summary>In-memory environment variables (per scope) and file set, with Windows path semantics.</summary>
internal sealed class FakeSystemEnvironment : ISystemEnvironment
{
    private readonly Dictionary<(string, EnvironmentVariableTarget), string> _variables = [];

    public HashSet<string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

    public FakeSystemEnvironment Set(string name, string value, EnvironmentVariableTarget target = EnvironmentVariableTarget.Process)
    {
        _variables[(name.ToUpperInvariant(), target)] = value;
        return this;
    }

    public FakeSystemEnvironment WithFile(string path)
    {
        Files.Add(path);
        return this;
    }

    public string? GetEnvironmentVariable(string name, EnvironmentVariableTarget target = EnvironmentVariableTarget.Process) =>
        _variables.TryGetValue((name.ToUpperInvariant(), target), out var value) ? value : null;

    public bool FileExists(string path) => Files.Contains(path);
}

internal sealed class FakeServiceStatusSource(Func<string, ServiceState> handler) : IServiceStatusSource
{
    public FakeServiceStatusSource(ServiceState state)
        : this(_ => state)
    {
    }

    public ConcurrentQueue<string> Calls { get; } = new();

    public Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken)
    {
        Calls.Enqueue(serviceName);
        return Task.FromResult(handler(serviceName));
    }
}

internal sealed class FakeWslStatusService(WslStatus status) : IWslStatusService
{
    public Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(status);
}

internal sealed class FakeWingetInstaller(bool available) : IWingetInstaller
{
    public int AvailabilityChecks { get; private set; }

    public Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
    {
        AvailabilityChecks++;
        return Task.FromResult(available);
    }

    public Task<WingetResult> InstallUsbipdAsync(bool upgrade, CancellationToken cancellationToken) =>
        Task.FromResult(new WingetResult(0));
}

internal sealed class FakeVisibleProcessRunner(Func<ProcessCall, VisibleProcessResult> handler) : IVisibleProcessRunner
{
    public ConcurrentQueue<ProcessCall> Calls { get; } = new();

    public Task<VisibleProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var call = new ProcessCall(fileName, arguments.ToArray(), timeout);
        Calls.Enqueue(call);
        return Task.FromResult(handler(call));
    }
}
