using Portlotse.Core.Devices;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Demo;

/// <summary>
/// In-memory <see cref="IUsbipdClient"/> for <c>--demo</c>: fixed sample devices in every state, mutations
/// change the in-memory state after a short artificial delay. Never starts a process.
/// </summary>
public sealed class FakeUsbipdClient : IUsbipdClient
{
    /// <summary>Client address reported for attached devices.</summary>
    public const string WslAddress = "172.20.0.2";

    /// <summary>A sample device without a last-seen time.</summary>
    internal const string NeverSeenInstanceId = @"USB\VID_10C4&PID_EA60\DEMO0000000000000007";

    private readonly Lock _lock = new();
    private readonly TimeProvider _timeProvider;
    private readonly List<UsbDevice> _devices;
    private int _nextGuid = 100;

    public FakeUsbipdClient(TimeProvider? timeProvider = null, IEnumerable<UsbDevice>? devices = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _devices = (devices ?? SampleDevices()).ToList();
    }

    /// <summary>Artificial duration of mutating calls.</summary>
    public TimeSpan Latency { get; init; } = TimeSpan.FromMilliseconds(600);

    /// <summary>Reported usbipd version.</summary>
    public Version Version { get; init; } = new(5, 3, 0);

    /// <summary>Sample devices in every <see cref="UsbDeviceState"/>.</summary>
    public static IReadOnlyList<UsbDevice> SampleDevices() =>
    [
        new()
        {
            BusId = "1-2",
            Description = "Arduino Uno (COM4)",
            InstanceId = @"USB\VID_2341&PID_0043\DEMO0000000000000001",
        },
        new()
        {
            BusId = "1-3",
            Description = "STM32 STLink",
            InstanceId = @"USB\VID_0483&PID_3748\DEMO0000000000000002",
            PersistedGuid = DemoGuid(2),
        },
        new()
        {
            BusId = "1-4",
            Description = "YubiKey OTP+FIDO+CCID",
            InstanceId = @"USB\VID_1050&PID_0407\5&DEMO0000&0&4",
            PersistedGuid = DemoGuid(3),
            ClientIPAddress = WslAddress,
            StubInstanceId = @"USB\VID_80EE&PID_CAFE\DEMOSTUB0004",
        },
        new()
        {
            BusId = null,
            Description = "USB-SERIAL CH340 (COM3)",
            InstanceId = @"USB\VID_1A86&PID_7523\5&DEMO0000&0&5",
            PersistedGuid = DemoGuid(4),
        },
        new()
        {
            BusId = null,
            Description = "USBasp",
            InstanceId = @"USB\VID_16C0&PID_05DC\5&DEMO0000&0&6",
            PersistedGuid = DemoGuid(5),
        },
        new()
        {
            BusId = null,
            Description = "Silicon Labs CP210x USB to UART Bridge (COM5)",
            InstanceId = NeverSeenInstanceId,
            PersistedGuid = DemoGuid(6),
        },
        new()
        {
            BusId = BusId.IncompatibleHub,
            Description = "USB Input Device",
            InstanceId = @"USB\VID_046D&PID_C52B\6&DEMO0000&0&1",
        },
    ];

    /// <inheritdoc />
    public Task<IReadOnlyList<UsbDevice>> GetStateAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_lock)
        {
            return Task.FromResult<IReadOnlyList<UsbDevice>>(_devices.ToArray());
        }
    }

    /// <inheritdoc />
    public Task<Version> GetVersionAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Version);
    }

    /// <inheritdoc />
    public Task AttachAsync(string busId, CancellationToken cancellationToken) =>
        MutateAsync(busId, device =>
        {
            if (!device.IsBound)
            {
                throw Error(UsbipdErrorKind.DeviceNotShared, $"Device is not shared; run 'usbipd bind --busid {busId}' as administrator first.");
            }

            if (device.IsAttached)
            {
                throw Error(UsbipdErrorKind.DeviceAlreadyAttached, "Device is already attached to a client.");
            }

            return device with { ClientIPAddress = WslAddress, StubInstanceId = @"USB\VID_80EE&PID_CAFE\DEMOSTUB" + busId };
        }, cancellationToken);

    /// <inheritdoc />
    public Task DetachAsync(string busId, CancellationToken cancellationToken) =>
        MutateAsync(busId, device => device with { ClientIPAddress = null, StubInstanceId = null }, cancellationToken);

    /// <inheritdoc />
    public Task BindAsync(string busId, bool force, CancellationToken cancellationToken) =>
        MutateAsync(busId, device => device.IsBound
            ? device with { IsForced = device.IsForced || force }
            : device with { PersistedGuid = DemoGuid(Interlocked.Increment(ref _nextGuid)), IsForced = force }, cancellationToken);

    /// <inheritdoc />
    public Task UnbindAsync(string busId, CancellationToken cancellationToken) =>
        MutateAsync(busId, Unshared, cancellationToken);

    /// <inheritdoc />
    public async Task UnbindByGuidAsync(Guid persistedGuid, CancellationToken cancellationToken)
    {
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            var index = _devices.FindIndex(d => d.PersistedGuid == persistedGuid);
            if (index < 0)
            {
                throw Error(UsbipdErrorKind.DeviceNotFound, $"There is no device with guid '{persistedGuid:D}'.");
            }

            // usbipd forgets a disconnected device once it is no longer shared.
            if (_devices[index].IsConnected)
            {
                _devices[index] = Unshared(_devices[index]);
            }
            else
            {
                _devices.RemoveAt(index);
            }
        }
    }

    /// <inheritdoc />
    public async Task UnbindByGuidsAsync(IReadOnlyList<Guid> persistedGuids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(persistedGuids);
        foreach (var guid in persistedGuids)
        {
            await UnbindByGuidAsync(guid, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>In-memory last-seen times for the sample devices that are not connected.</summary>
    public static LastSeenStore SampleLastSeen(TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(timeProvider);
        var store = new LastSeenStore(path: null, timeProvider);
        var time = timeProvider.GetUtcNow();
        foreach (var device in SampleDevices().Where(d => !d.IsConnected && d.InstanceId != NeverSeenInstanceId))
        {
            time -= TimeSpan.FromHours(26);
            store.Set(device.InstanceId, time);
        }

        return store;
    }

    private static UsbDevice Unshared(UsbDevice device) => device with
    {
        PersistedGuid = null,
        IsForced = false,
        ClientIPAddress = null,
        StubInstanceId = null,
    };

    private async Task DelayAsync(CancellationToken cancellationToken)
    {
        if (Latency > TimeSpan.Zero)
        {
            await Task.Delay(Latency, _timeProvider, cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
    }

    private async Task MutateAsync(string busId, Func<UsbDevice, UsbDevice> change, CancellationToken cancellationToken)
    {
        BusId.ThrowIfInvalid(busId);
        await DelayAsync(cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            var index = _devices.FindIndex(d => string.Equals(d.BusId, busId, StringComparison.Ordinal));
            if (index < 0)
            {
                throw Error(UsbipdErrorKind.DeviceNotFound, $"There is no device with busid '{busId}'.");
            }

            _devices[index] = change(_devices[index]);
        }
    }

    private static UsbipdException Error(UsbipdErrorKind kind, string message) =>
        new(new UsbipdError(kind, message, 1, "usbipd: error: " + message));

    private static Guid DemoGuid(int n) => new($"00000000-0000-4000-8000-{n:x12}");
}
