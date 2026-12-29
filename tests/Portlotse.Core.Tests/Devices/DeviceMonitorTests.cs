using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceMonitorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class FakeSource : IDeviceChangeSource
    {
        public event EventHandler? Changed;

        public bool Started { get; private set; }

        public void Start() => Started = true;

        public void Raise() => Changed?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public async Task A_device_change_updates_the_list_after_the_debounce_time()
    {
        var device = new UsbDevice { InstanceId = @"USB\VID_0001&PID_0001\A", BusId = "1-1" };
        IReadOnlyList<UsbDevice> devices = [];
        var time = new FakeTimeProvider();
        var source = new FakeSource();
        using var state = new DeviceStateService(new StubClient { State = () => devices });
        using var monitor = new DeviceMonitor(state, source, time);
        monitor.Start();
        source.Started.Should().BeTrue();
        await Task.Delay(100, Ct);

        devices = [device];
        source.Raise();
        await Task.Delay(100, Ct);
        state.Devices.Should().BeEmpty();
        time.Advance(TimeSpan.FromMilliseconds(500));
        await Task.Delay(100, Ct);

        state.Devices.Should().Equal(device);
    }

    [Fact]
    public async Task Errors_are_reported_once_until_they_change()
    {
        Exception? error = null;
        using var state = new DeviceStateService(new StubClient { State = () => error is null ? [] : throw error });
        using var monitor = new DeviceMonitor(state, new FakeSource(), new FakeTimeProvider());
        var reported = new List<Exception?>();
        monitor.LastErrorChanged += (_, _) => reported.Add(monitor.LastError);

        await monitor.RefreshAsync(Ct);
        reported.Should().BeEmpty();

        var first = error = new UsbipdException(new UsbipdError(UsbipdErrorKind.Timeout, "slow", -1, ""));
        await monitor.RefreshAsync(Ct);
        await monitor.RefreshAsync(Ct);
        error = null;
        await monitor.RefreshAsync(Ct);
        await monitor.RefreshAsync(Ct);

        reported.Should().Equal(first, null);
    }

    [Fact]
    public async Task Cancellation_is_not_an_error()
    {
        using var state = new DeviceStateService(new StubClient());
        using var monitor = new DeviceMonitor(state, new FakeSource(), new FakeTimeProvider());

        var act = () => monitor.RefreshAsync(new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();
        monitor.LastError.Should().BeNull();
    }
}
