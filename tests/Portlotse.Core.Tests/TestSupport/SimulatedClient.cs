using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Tests.TestSupport;

/// <summary>Devices that can be plugged in, unplugged and made to fail. Records the mutating calls.</summary>
internal sealed class SimulatedClient : IUsbipdClient
{
    private readonly Lock _lock = new();
    private readonly List<UsbDevice> _devices = [];
    private readonly List<string> _calls = [];
    private int _running;

    /// <summary>Error of the next calls of a command ("attach", "bind", …), or <c>null</c> for success.</summary>
    public Func<string, UsbipdErrorKind?> Fail { get; set; } = _ => null;

    /// <summary>Runs before a command takes effect.</summary>
    public Func<string, Task> Before { get; set; } = _ => Task.CompletedTask;

    public bool Overlapped { get; private set; }

    public string[] Calls
    {
        get
        {
            lock (_lock)
            {
                return [.. _calls];
            }
        }
    }

    public int Count(string command) => Calls.Count(c => c.StartsWith(command + " ", StringComparison.Ordinal));

    public void Plug(UsbDevice device)
    {
        lock (_lock)
        {
            _devices.RemoveAll(d => d.InstanceId == device.InstanceId);
            _devices.Add(device);
        }
    }

    public void Unplug(string instanceId)
    {
        lock (_lock)
        {
            _devices.RemoveAll(d => d.InstanceId == instanceId);
        }
    }

    public void Change(string instanceId, Func<UsbDevice, UsbDevice> change)
    {
        lock (_lock)
        {
            var index = _devices.FindIndex(d => d.InstanceId == instanceId);
            _devices[index] = change(_devices[index]);
        }
    }

    public Task<IReadOnlyList<UsbDevice>> GetStateAsync(CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<UsbDevice>>(_devices.ToArray());
        }
    }

    public Task<Version> GetVersionAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task AttachAsync(string busId, CancellationToken cancellationToken) =>
        RunAsync("attach", busId, d => d with { ClientIPAddress = "172.20.0.2" });

    public Task DetachAsync(string busId, CancellationToken cancellationToken) =>
        RunAsync("detach", busId, d => d with { ClientIPAddress = null });

    public Task BindAsync(string busId, bool force, CancellationToken cancellationToken) =>
        RunAsync("bind", busId, d => d with { PersistedGuid = Guid.NewGuid() });

    public Task UnbindAsync(string busId, CancellationToken cancellationToken) =>
        RunAsync("unbind", busId, d => d with { ClientIPAddress = null, PersistedGuid = null });

    public Task UnbindByGuidAsync(Guid persistedGuid, CancellationToken cancellationToken) => throw new NotSupportedException();

    public Task UnbindByGuidsAsync(IReadOnlyList<Guid> persistedGuids, CancellationToken cancellationToken) => throw new NotSupportedException();

    private async Task RunAsync(string command, string busId, Func<UsbDevice, UsbDevice> change)
    {
        Overlapped |= Interlocked.Increment(ref _running) > 1;
        try
        {
            lock (_lock)
            {
                _calls.Add($"{command} {busId}");
            }

            await Before(command);
            if (Fail(command) is { } kind)
            {
                throw new UsbipdException(new UsbipdError(kind, kind.ToString(), 1, string.Empty));
            }

            lock (_lock)
            {
                var index = _devices.FindIndex(d => d.BusId == busId);
                if (index < 0)
                {
                    throw new UsbipdException(new UsbipdError(UsbipdErrorKind.DeviceNotFound, busId, 1, string.Empty));
                }

                _devices[index] = change(_devices[index]);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _running);
        }
    }
}
