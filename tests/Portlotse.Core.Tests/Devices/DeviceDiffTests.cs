using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceDiffTests
{
    private static readonly IReadOnlyList<UsbDevice> Mixed = UsbipdOutputParser.ParseState(Fixture.Read("state-mixed.json"));

    private static UsbDevice Device(string id, string? busId = "1-1", string? client = null) =>
        new() { InstanceId = id, BusId = busId, ClientIPAddress = client, Description = id };

    [Fact]
    public void Identical_snapshots_produce_empty_change_set()
    {
        var copy = UsbipdOutputParser.ParseState(Fixture.Read("state-mixed.json"));

        DeviceDiff.Compute(Mixed, copy).Should().BeSameAs(DeviceChangeSet.Empty);
    }

    [Fact]
    public void Order_does_not_matter()
    {
        DeviceDiff.Compute(Mixed, Mixed.Reverse()).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void From_empty_everything_is_added()
    {
        var changes = DeviceDiff.Compute([], Mixed);

        changes.Added.Should().BeEquivalentTo(Mixed);
        changes.Removed.Should().BeEmpty();
        changes.Changed.Should().BeEmpty();
    }

    [Fact]
    public void Detects_added_removed_and_changed()
    {
        UsbDevice[] before = [Device("A"), Device("B"), Device("C", "1-3")];
        UsbDevice[] after = [Device("A"), Device("C", "1-3", client: "172.20.0.2"), Device("D")];

        var changes = DeviceDiff.Compute(before, after);

        changes.Added.Should().ContainSingle().Which.InstanceId.Should().Be("D");
        changes.Removed.Should().ContainSingle().Which.InstanceId.Should().Be("B");
        var change = changes.Changed.Should().ContainSingle().Subject;
        change.Previous.State.Should().Be(UsbDeviceState.NotShared);
        change.Current.State.Should().Be(UsbDeviceState.Attached);
    }

    [Fact]
    public void Attach_in_fixture_is_a_change_not_a_replacement()
    {
        var detached = UsbipdOutputParser.ParseState(
            Fixture.Read("state-mixed.json").Replace("\"172.20.0.2\"", "null", StringComparison.Ordinal));

        var changes = DeviceDiff.Compute(detached, Mixed);

        changes.Added.Should().BeEmpty();
        changes.Removed.Should().BeEmpty();
        changes.Changed.Should().ContainSingle().Which.Current.BusId.Should().Be("1-4");
    }

    [Fact]
    public void Instance_ids_are_compared_case_insensitively()
    {
        var changes = DeviceDiff.Compute([Device(@"USB\VID_1&PID_2\ABC")], [Device(@"usb\vid_1&pid_2\abc")]);

        changes.Added.Should().BeEmpty();
        changes.Removed.Should().BeEmpty();
        changes.Changed.Should().ContainSingle();
    }

    [Fact]
    public void Duplicate_instance_ids_keep_first()
    {
        var changes = DeviceDiff.Compute([], [Device("A", "1-1"), Device("A", "1-2")]);

        changes.Added.Should().ContainSingle().Which.BusId.Should().Be("1-1");
    }
}
