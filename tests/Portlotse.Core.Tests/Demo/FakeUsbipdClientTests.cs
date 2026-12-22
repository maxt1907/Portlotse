using FluentAssertions;
using Portlotse.Core.Demo;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Demo;

public class FakeUsbipdClientTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FakeUsbipdClient Client() => new() { Latency = TimeSpan.Zero };

    private static async Task<UsbDevice> DeviceAsync(FakeUsbipdClient client, string busId) =>
        (await client.GetStateAsync(Ct)).Single(d => d.BusId == busId);

    [Fact]
    public async Task Sample_devices_cover_every_state()
    {
        var devices = await Client().GetStateAsync(Ct);

        devices.Select(d => d.State).Distinct().Should().BeEquivalentTo(Enum.GetValues<UsbDeviceState>());
        devices.Should().OnlyContain(d => d.VidPid != null);
        devices.Select(d => d.InstanceId).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task Bind_then_attach_then_detach_then_unbind()
    {
        var client = Client();

        await client.BindAsync("1-2", force: false, Ct);
        (await DeviceAsync(client, "1-2")).State.Should().Be(UsbDeviceState.Shared);

        await client.AttachAsync("1-2", Ct);
        (await DeviceAsync(client, "1-2")).State.Should().Be(UsbDeviceState.Attached);

        await client.DetachAsync("1-2", Ct);
        (await DeviceAsync(client, "1-2")).State.Should().Be(UsbDeviceState.Shared);

        await client.UnbindAsync("1-2", Ct);
        (await DeviceAsync(client, "1-2")).State.Should().Be(UsbDeviceState.NotShared);
    }

    [Fact]
    public async Task Attach_of_unshared_device_fails_like_usbipd()
    {
        var act = () => Client().AttachAsync("1-2", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.DeviceNotShared);
    }

    [Fact]
    public async Task Attach_of_attached_device_fails()
    {
        var act = () => Client().AttachAsync("1-4", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.DeviceAlreadyAttached);
    }

    [Fact]
    public async Task Unknown_bus_id_fails_with_device_not_found()
    {
        var act = () => Client().DetachAsync("9-9", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.DeviceNotFound);
    }

    [Fact]
    public async Task Cancellation_is_honored()
    {
        var client = new FakeUsbipdClient { Latency = TimeSpan.FromSeconds(30) };
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));

        var act = () => client.BindAsync("1-2", false, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        (await DeviceAsync(client, "1-2")).IsBound.Should().BeFalse();
    }

    [Theory]
    [InlineData(PrerequisiteStatus.Ok)]
    [InlineData(PrerequisiteStatus.UsbipdMissing)]
    [InlineData(PrerequisiteStatus.UsbipdOutdated)]
    [InlineData(PrerequisiteStatus.ServiceStopped)]
    [InlineData(PrerequisiteStatus.WslMissing)]
    public async Task Demo_checker_reports_configured_status_consistently(PrerequisiteStatus status)
    {
        var report = await new DemoPrerequisiteChecker(new DemoPrerequisiteState(status)).CheckAsync(Ct);

        report.Status.Should().Be(status);
        PrerequisiteChecker.Evaluate(report.UsbipdPath, report.UsbipdVersion, report.ServiceState, report.Wsl!).Should().Be(status);
    }

    [Fact]
    public async Task Demo_actions_fix_the_status()
    {
        var state = new DemoPrerequisiteState(PrerequisiteStatus.ServiceStopped);
        (await new DemoServiceController(state).StartAsync("usbipd", Ct)).Succeeded.Should().BeTrue();
        state.Status.Should().Be(PrerequisiteStatus.Ok);

        state.Status = PrerequisiteStatus.UsbipdMissing;
        (await new DemoWingetInstaller(state).InstallUsbipdAsync(false, Ct)).Succeeded.Should().BeTrue();
        state.Status.Should().Be(PrerequisiteStatus.Ok);
    }
}
