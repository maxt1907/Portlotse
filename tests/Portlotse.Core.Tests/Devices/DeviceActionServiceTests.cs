using FluentAssertions;
using Portlotse.Core.Demo;
using Portlotse.Core.Devices;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceActionServiceTests
{
    // Instance IDs and GUIDs from tests/Fixtures/state-mixed.json.
    private const string NotShared = @"USB\VID_1050&PID_0407\5&FAKE0000&0&2";
    private const string Shared = @"USB\VID_0483&PID_3748\FAKESERIAL0001";
    private const string Attached = @"USB\VID_1A86&PID_7523\5&FAKE0000&0&4";
    private const string Disconnected = @"USB\VID_2341&PID_0043\FAKESERIAL0002";
    private const string IncompatibleHub = @"USB\VID_046D&PID_C52B\6&FAKE0000&0&1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Runs the real <see cref="UsbipdClient"/> and records every non-state command in order.</summary>
    private sealed class Harness
    {
        private readonly List<string> _commands = [];

        public Harness(string state, ElevatedProcessResult? elevated = null, UsbipdException? wslError = null, string? attachError = null, string? detachError = null)
        {
            var runner = new FakeProcessRunner(call =>
            {
                if (call.Arguments[0] == "state")
                {
                    return FakeProcessRunner.Ok(state);
                }

                _commands.Add(string.Join(' ', call.Arguments));
                var error = call.Arguments[0] switch { "attach" => attachError, "detach" => detachError, _ => null };
                return error is null ? FakeProcessRunner.Ok() : new ProcessResult(1, string.Empty, error, TimedOut: false);
            });
            var elevation = new FakeElevatedRunner(call =>
            {
                _commands.Add("elevated " + string.Join(' ', call.Arguments));
                return elevated ?? new ElevatedProcessResult(0);
            });
            var client = new UsbipdClient(runner, elevation, new UsbipdClientOptions { DetachSettleTimeout = TimeSpan.Zero });
            Service = new DeviceActionService(client, new DeviceStateService(client), wslStarter: new RecordingWslStarter(_commands, wslError));
        }

        public DeviceActionService Service { get; }

        public IReadOnlyList<string> Commands => _commands;
    }

    /// <summary>Records nothing on success, so the other tests see usbipd commands only.</summary>
    private sealed class RecordingWslStarter(List<string> commands, UsbipdException? error) : IWslStarter
    {
        public Task EnsureRunningAsync(CancellationToken cancellationToken)
        {
            if (error is null)
            {
                return Task.CompletedTask;
            }

            commands.Add("start WSL");
            return Task.FromException(error);
        }

        public Task StartAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task Attach_starts_wsl_first_and_stops_if_that_fails()
    {
        var harness = new Harness(Fixture.Read("state-mixed.json"), wslError: new UsbipdException("WSL failed"));

        var act = () => harness.Service.AttachAsync(Shared, Ct);

        await act.Should().ThrowAsync<UsbipdException>().WithMessage("WSL failed");
        harness.Commands.Should().Equal("start WSL");
    }

    private static Harness Mixed(ElevatedProcessResult? elevated = null) => new(Fixture.Read("state-mixed.json"), elevated);

    [Fact]
    public async Task Attach_does_not_start_wsl_if_told_so()
    {
        var error = new UsbipdException(new UsbipdError(UsbipdErrorKind.WslStartFailed, "no", -1, string.Empty));
        var harness = new Harness(Fixture.Read("state-mixed.json"), wslError: error);

        await harness.Service.AttachAsync(Shared, startWsl: false, Ct);

        harness.Commands.Should().ContainSingle().Which.Should().StartWith("attach");
    }

    [Fact]
    public async Task Attach_succeeds_if_someone_else_was_faster()
    {
        var harness = new Harness(Fixture.Read("state-mixed.json"), attachError: "usbipd: error: Device with busid '1-3' is already attached to a client.");

        await harness.Service.AttachAsync(Shared, Ct);

        harness.Commands.Should().ContainSingle().Which.Should().StartWith("attach");
    }

    [Fact]
    public async Task Detach_and_attach_announce_who_owns_the_device()
    {
        var harness = new Harness(Fixture.Read("state-mixed.json"));
        var releases = new List<DeviceRelease>();
        harness.Service.ReleaseChanged += (_, e) =>
        {
            harness.Commands.Should().BeEmpty("it is announced before anything happens");
            releases.Add(e);
        };

        await harness.Service.AttachAsync(Attached, Ct);
        await harness.Service.DetachAsync(Attached, unbind: false, Ct);

        releases.Should().Equal(new DeviceRelease(Attached, false), new DeviceRelease(Attached, true));
    }

    [Fact]
    public async Task A_failed_detach_takes_the_release_back()
    {
        var harness = new Harness(Fixture.Read("state-mixed.json"), detachError: "usbipd: error: Something went wrong.");
        var releases = new List<bool>();
        harness.Service.ReleaseChanged += (_, e) => releases.Add(e.IsReleased);

        var detach = () => harness.Service.DetachAsync(Attached, unbind: false, Ct);

        await detach.Should().ThrowAsync<UsbipdException>();
        releases.Should().Equal(true, false);
    }

    [Fact]
    public async Task Attach_of_unshared_device_binds_first()
    {
        var harness = Mixed();

        await harness.Service.AttachAsync(NotShared, Ct);

        harness.Commands.Should().Equal("elevated bind --busid 1-2", "attach --busid 1-2 --wsl");
    }

    [Fact]
    public async Task Attach_of_shared_device_needs_no_elevation()
    {
        var harness = Mixed();

        await harness.Service.AttachAsync(Shared, Ct);

        harness.Commands.Should().Equal("attach --busid 1-3 --wsl");
    }

    [Fact]
    public async Task Attach_of_attached_device_does_nothing()
    {
        var harness = Mixed();

        await harness.Service.AttachAsync(Attached, Ct);

        harness.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task Declined_elevation_stops_before_attach()
    {
        var harness = Mixed(ElevatedProcessResult.UserDeclined);

        var act = () => harness.Service.AttachAsync(NotShared, Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.ElevationDeclined);
        harness.Commands.Should().Equal("elevated bind --busid 1-2");
    }

    [Theory]
    [InlineData(Disconnected)]
    [InlineData(IncompatibleHub)]
    [InlineData(@"USB\VID_0000&PID_0000\UNPLUGGED")]
    public async Task Attach_without_a_usable_device_fails_with_not_found(string instanceId)
    {
        var harness = Mixed();

        var act = () => harness.Service.AttachAsync(instanceId, Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.DeviceNotFound);
        harness.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task Detach_keeps_the_device_shared_by_default()
    {
        var harness = Mixed();

        await harness.Service.DetachAsync(Attached, unbind: false, Ct);

        harness.Commands.Should().Equal("detach --busid 1-4");
    }

    [Fact]
    public async Task Detach_with_unbind_runs_both_in_order()
    {
        var harness = Mixed();

        await harness.Service.DetachAsync(Attached, unbind: true, Ct);

        harness.Commands.Should().Equal("detach --busid 1-4", "elevated unbind --busid 1-4");
    }

    [Fact]
    public async Task Unbind_of_disconnected_device_uses_the_guid()
    {
        var harness = Mixed();

        await harness.Service.UnbindAsync(Disconnected, Ct);

        harness.Commands.Should().Equal("elevated unbind --guid 00000000-0000-4000-8000-000000000002");
    }

    [Fact]
    public async Task Bind_and_unbind_are_no_ops_when_already_in_that_state()
    {
        var harness = Mixed();

        await harness.Service.BindAsync(Shared, Ct);
        await harness.Service.UnbindAsync(NotShared, Ct);

        harness.Commands.Should().BeEmpty();
    }

    [Theory]
    [InlineData(NotShared, "elevated bind --busid 1-2 --force")]
    [InlineData(Shared, "elevated bind --busid 1-3 --force")]
    public async Task Force_share_binds_with_force(string instanceId, string expected)
    {
        var harness = Mixed();

        await harness.Service.ForceShareAsync(instanceId, Ct);

        harness.Commands.Should().Equal(expected);
    }

    [Fact]
    public async Task Force_share_of_forced_device_does_nothing()
    {
        var harness = Mixed();

        await harness.Service.ForceShareAsync(@"USB\VID_0BDA&PID_0129\FAKESERIAL0003", Ct);

        harness.Commands.Should().BeEmpty();
    }

    /// <summary>Three saved devices, one connected shared device.</summary>
    private static List<UsbDevice> Saved() =>
    [
        new() { InstanceId = @"USB\VID_0001&PID_0001\A", PersistedGuid = Guid(1) },
        new() { InstanceId = @"USB\VID_0001&PID_0001\B", PersistedGuid = Guid(2) },
        new() { InstanceId = @"USB\VID_0001&PID_0001\C", PersistedGuid = Guid(3) },
        new() { InstanceId = @"USB\VID_0001&PID_0001\D", PersistedGuid = Guid(4), BusId = "1-1" },
    ];

    private static Guid Guid(int n) => new($"00000000-0000-4000-8000-{n:x12}");

    [Fact]
    public async Task Unbind_saved_leaves_connected_and_unlisted_devices_alone()
    {
        var devices = Saved();
        var client = new FakeUsbipdClient(devices: devices) { Latency = TimeSpan.Zero };
        using var state = new DeviceStateService(client);

        // C is missing (not confirmed by the user); D has been plugged in since.
        await new DeviceActionService(client, state).UnbindSavedAsync(
            [devices[0].InstanceId, devices[1].InstanceId.ToLowerInvariant(), devices[3].InstanceId], Ct);

        state.Devices.Should().Equal(devices[2], devices[3]);
    }

    [Fact]
    public async Task Unbind_saved_reports_devices_that_are_still_shared()
    {
        // The harness accepts the command but never changes the state.
        var harness = Mixed();

        var act = () => harness.Service.UnbindSavedAsync([Disconnected], Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.UnbindIncomplete);
        harness.Commands.Should().Equal("elevated unbind --guid 00000000-0000-4000-8000-000000000002");
    }

    [Fact]
    public async Task Unbind_saved_without_matching_devices_does_nothing()
    {
        var harness = Mixed();

        await harness.Service.UnbindSavedAsync([Shared, NotShared], Ct);

        harness.Commands.Should().BeEmpty();
    }

    [Fact]
    public async Task Demo_client_supports_the_whole_round_trip()
    {
        var client = new FakeUsbipdClient { Latency = TimeSpan.Zero };
        using var state = new DeviceStateService(client);
        var service = new DeviceActionService(client, state);
        var id = FakeUsbipdClient.SampleDevices()[0].InstanceId;
        var disconnected = FakeUsbipdClient.SampleDevices().First(d => !d.IsConnected).InstanceId;

        await service.AttachAsync(id, Ct);
        await state.RefreshAsync(Ct);
        state.Find(id)!.State.Should().Be(UsbDeviceState.Attached);

        await service.DetachAsync(id, unbind: true, Ct);
        await service.UnbindAsync(disconnected, Ct);
        await state.RefreshAsync(Ct);
        state.Find(id)!.State.Should().Be(UsbDeviceState.NotShared);
        state.Find(disconnected).Should().BeNull();
    }

    [Theory]
    [InlineData(NotShared, true, false, true, false, true)]
    [InlineData(Shared, true, false, false, true, true)]
    [InlineData(Attached, false, true, false, true, false)]
    [InlineData(Disconnected, false, false, false, true, false)]
    [InlineData(IncompatibleHub, false, false, false, false, false)]
    public void Available_actions_follow_the_state(string instanceId, bool attach, bool detach, bool bind, bool unbind, bool force)
    {
        var device = UsbipdOutputParser.ParseState(Fixture.Read("state-mixed.json")).Single(d => d.InstanceId == instanceId);

        DeviceActions.For(device).Should().Be(new DeviceActions(attach, detach, bind, unbind, force));
    }
}
