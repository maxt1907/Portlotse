using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public sealed class RecentDevicesTests : IDisposable
{
    private readonly DeviceStateService _state = new(new StubClient());
    private readonly RecentDevices _recent;

    public RecentDevicesTests() => _recent = new RecentDevices(_state);

    public void Dispose()
    {
        _recent.Dispose();
        _state.Dispose();
    }

    [Fact]
    public void Newest_first_then_shared_ones()
    {
        _state.Apply([Device(1), Device(2), Shared(3)]);
        _state.Apply([Device(1), Device(2), Shared(3), Device(4)]);
        _state.Apply([Device(1), Device(2), Shared(3), Device(4), Device(5)]);

        Attachable().Should().Equal("5", "4", "3", "1", "2");
        Attachable(maximum: 2).Should().Equal("5", "4");
    }

    [Fact]
    public void Plugging_in_again_counts()
    {
        _state.Apply([Shared(1), Device(2), Device(3)]);
        _state.Apply([Shared(1) with { BusId = null }, Device(3)]);
        Attachable().Should().Equal("3");

        _state.Apply([Shared(1), Device(3)]);
        _state.Apply([Shared(1), Device(2), Device(3)]);

        Attachable().Should().Equal("2", "1", "3");
    }

    [Fact]
    public void Sharing_attaching_and_detaching_do_not_count()
    {
        _state.Apply([Device(1)]);
        _state.Apply([Device(1), Device(2)]);
        _state.Apply([Shared(1) with { ClientIPAddress = "172.20.0.2" }, Device(2)]);
        Attachable().Should().Equal("2");

        _state.Apply([Shared(1), Device(2)]);

        Attachable().Should().Equal("2", "1");
    }

    [Fact]
    public void Devices_that_cannot_be_attached_are_left_out()
    {
        _state.Apply([Device(1) with { BusId = BusId.IncompatibleHub }, Shared(2) with { BusId = null }]);

        Attachable().Should().BeEmpty();
    }

    private static UsbDevice Device(int port) => new() { BusId = $"1-{port}", InstanceId = $@"USB\VID_1A86&PID_7523\{port}" };

    private static UsbDevice Shared(int port) => Device(port) with { PersistedGuid = Guid.NewGuid() };

    private IEnumerable<string> Attachable(int maximum = 5) => _recent.GetAttachable(maximum).Select(d => d.SerialNumber!);
}
