using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceStateServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static IReadOnlyList<UsbDevice> Mixed() => UsbipdOutputParser.ParseState(Fixture.Read("state-mixed.json"));

    [Fact]
    public async Task First_refresh_reports_all_devices_as_added()
    {
        var client = new StubClient { State = Mixed };
        using var service = new DeviceStateService(client);
        DeviceChangeSet? raised = null;
        service.DevicesChanged += (_, changes) => raised = changes;

        var changes = await service.RefreshAsync(Ct);

        changes.Added.Should().HaveCount(6);
        raised.Should().BeSameAs(changes);
        service.Devices.Should().HaveCount(6);
    }

    [Fact]
    public async Task Unchanged_refresh_does_not_raise_event()
    {
        var client = new StubClient { State = Mixed };
        using var service = new DeviceStateService(client);
        await service.RefreshAsync(Ct);
        var raised = 0;
        service.DevicesChanged += (_, _) => raised++;

        var changes = await service.RefreshAsync(Ct);

        changes.IsEmpty.Should().BeTrue();
        raised.Should().Be(0);
    }

    [Fact]
    public async Task Unplug_is_reported_as_removed()
    {
        var client = new StubClient { State = Mixed };
        using var service = new DeviceStateService(client);
        await service.RefreshAsync(Ct);
        client.State = () => Mixed().Where(d => d.BusId != "1-2").ToList();

        var changes = await service.RefreshAsync(Ct);

        changes.Removed.Should().ContainSingle().Which.BusId.Should().Be("1-2");
        service.Find(@"usb\vid_1050&pid_0407\5&fake0000&0&2").Should().BeNull();
        service.Find(@"usb\vid_0483&pid_3748\fakeserial0001").Should().NotBeNull();
    }

    [Fact]
    public async Task Failed_refresh_keeps_current_list()
    {
        var client = new StubClient { State = Mixed };
        using var service = new DeviceStateService(client);
        await service.RefreshAsync(Ct);
        client.State = () => throw new UsbipdException(new UsbipdError(UsbipdErrorKind.Timeout, "t", -1, ""));

        var act = () => service.RefreshAsync(Ct);

        await act.Should().ThrowAsync<UsbipdException>();
        service.Devices.Should().HaveCount(6);
    }

    [Fact]
    public void Apply_returns_snapshot_that_is_not_affected_by_later_changes_to_the_input()
    {
        using var service = new DeviceStateService(new StubClient());
        var input = Mixed().ToList();

        service.Apply(input);
        input.Clear();

        service.Devices.Should().HaveCount(6);
    }
}
