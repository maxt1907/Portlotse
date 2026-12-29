using System.Collections.Concurrent;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.AutoAttach;

public sealed class AutoAttachServiceTests : IDisposable
{
    private static readonly UsbDevice Serial = new()
    {
        BusId = "1-2",
        Description = "USB Serial Converter",
        InstanceId = @"USB\VID_0403&PID_6001\SERIAL01",
        PersistedGuid = new Guid("333412f3-9a7b-40f4-963f-0eb05a3b6680"),
    };

    private static readonly UsbDevice Mouse = new()
    {
        BusId = "1-3",
        Description = "USB Input Device",
        InstanceId = @"USB\VID_046D&PID_C547\C&143978B9&0&3",
        PersistedGuid = new Guid("333412f3-9a7b-40f4-963f-0eb05a3b6681"),
    };

    private readonly TemporaryDirectory _directory = new();
    private readonly FakeTimeProvider _time = new();
    private readonly SimulatedClient _client = new();
    private readonly WslSimulation _wsl = new();
    private readonly SettingsService _settings;
    private readonly DeviceStateService _state;
    private readonly DeviceActionService _actions;
    private readonly WslStatusMonitor _monitor;
    private readonly AutoAttachService _service;
    private readonly ConcurrentQueue<AutoAttachNotice> _notices = new();

    public AutoAttachServiceTests()
    {
        _settings = new SettingsService(_directory.File("settings.json"));
        _state = new DeviceStateService(_client);
        _wsl.Settings = _settings;
        _actions = new DeviceActionService(_client, _state, wslStarter: _wsl);
        _monitor = new WslStatusMonitor(_wsl, _time);
        _service = new AutoAttachService(
            _settings, _state, _actions, _monitor, new InputDeviceDetector(new NullDeviceClassProvider(), _time), _time);
        _service.Notified += (_, notice) => _notices.Enqueue(notice);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _service.Dispose();
        _monitor.Dispose();
        _settings.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public async Task Attaches_a_device_that_is_plugged_in()
    {
        var rule = await StartAsync(Serial);
        Status(rule).Should().Be(AutoAttachStatus.NotConnected);

        await PlugAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.Attached);

        _client.Calls.Should().Equal("attach 1-2");
        _notices.Should().ContainSingle().Which.Should().Match<AutoAttachNotice>(
            n => n.Kind == AutoAttachNoticeKind.Attached && n.Device!.InstanceId == Serial.InstanceId);
    }

    [Fact]
    public async Task Attaches_at_start_once_usbipd_is_ready_and_shares_the_device_first()
    {
        _client.Plug(Serial with { PersistedGuid = null });
        var rule = await StartAsync(Serial, isReady: false);
        await PassTimeAsync(5);
        Status(rule).Should().Be(AutoAttachStatus.Inactive);

        _service.IsReady = true;
        await UntilAsync(rule, AutoAttachStatus.Attached);

        _client.Calls.Should().Equal("bind 1-2", "attach 1-2");
    }

    [Fact]
    public async Task Only_touches_devices_with_an_enabled_rule()
    {
        var rule = await StartAsync(Serial, r => r with { Enabled = false });
        await PlugAsync(Serial);
        await PlugAsync(Serial with { BusId = "1-9", InstanceId = @"USB\VID_0403&PID_6001\OTHER" });
        await PassTimeAsync(5);

        _client.Calls.Should().BeEmpty();
        Status(rule).Should().Be(AutoAttachStatus.Disabled);
        _service.IsActive.Should().BeFalse();

        Change(rule with { Enabled = true });
        await UntilAsync(rule, AutoAttachStatus.Attached);
        _client.Calls.Should().Equal("attach 1-2");
    }

    [Fact]
    public async Task Waits_for_wsl_and_attaches_when_it_starts()
    {
        _wsl.IsRunning = false;
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial with { PersistedGuid = null });
        await UntilAsync(rule, AutoAttachStatus.WaitingForWsl);
        _service.IsWaitingForWsl.Should().BeTrue();

        // Neither starts WSL nor asks for administrator rights in vain.
        _monitor.Start();
        await PassTimeAsync(60);
        _client.Calls.Should().BeEmpty();
        _wsl.Starts.Should().Be(0);

        _wsl.IsRunning = true;
        await UntilAsync(rule, AutoAttachStatus.Attached);
        _client.Calls.Should().Equal("bind 1-2", "attach 1-2");
        _service.IsWaitingForWsl.Should().BeFalse();
    }

    [Fact]
    public async Task Starts_wsl_only_if_the_setting_is_on()
    {
        _wsl.IsRunning = false;
        _settings.Update(s => s with { StartWslAutomatically = true });
        var rule = await StartAsync(Serial);

        await PlugAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.Attached);

        _wsl.Starts.Should().Be(1);
    }

    [Fact]
    public async Task Shutting_wsl_down_does_not_start_it_again()
    {
        _settings.Update(s => s with { StartWslAutomatically = true });
        var rule = await AttachedAsync();

        _wsl.IsRunning = false;
        _client.Change(Serial.InstanceId, d => d with { ClientIPAddress = null });
        await RefreshAsync();
        await UntilAsync(rule, AutoAttachStatus.WaitingForWsl);

        // Windows recognizes the device anew.
        await UnplugAsync(Serial);
        await PassTimeAsync(4);
        await PlugAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.WaitingForWsl);
        _wsl.Starts.Should().Be(0);

        _wsl.IsRunning = true;
        _monitor.Start();
        await UntilAsync(rule, AutoAttachStatus.Attached);
        _wsl.Starts.Should().Be(0);
    }

    [Fact]
    public async Task Device_detached_by_the_user_stays_detached_until_it_is_plugged_in_again()
    {
        var rule = await AttachedAsync();

        await _actions.DetachAsync(Serial.InstanceId, unbind: false, Ct);
        await RefreshAsync();
        await UntilAsync(rule, AutoAttachStatus.Released);

        // Windows recognizes the device anew right after detaching.
        await UnplugAsync(Serial);
        await PassTimeAsync(1);
        await PlugAsync(Serial);
        await PassTimeAsync(20);
        Status(rule).Should().Be(AutoAttachStatus.Released);
        _client.Count("attach").Should().Be(1);

        // Really plugged in again, even if quickly.
        await UnplugAsync(Serial);
        await PassTimeAsync(1);
        await PlugAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.Attached);
        _client.Count("attach").Should().Be(2);
    }

    [Fact]
    public async Task Failed_detach_does_not_count_as_taken_back()
    {
        var rule = await AttachedAsync();
        await PassTimeAsync(11);
        _client.Fail = c => c == "detach" ? UsbipdErrorKind.DetachFailed : null;

        var act = () => _actions.DetachAsync(Serial.InstanceId, unbind: false, Ct);
        await act.Should().ThrowAsync<UsbipdException>();
        await LoseAsync();

        await UntilAsync(() => _client.Count("attach") == 2);
        await UntilAsync(rule, AutoAttachStatus.Attached);
    }

    [Fact]
    public async Task Device_that_resets_is_attached_again()
    {
        var rule = await AttachedAsync();
        await PassTimeAsync(11);

        await LoseAsync();

        await UntilAsync(() => _client.Count("attach") == 2);
        await UntilAsync(rule, AutoAttachStatus.Attached);
        State(rule).Error.Should().BeNull();
    }

    [Fact]
    public async Task Failing_rule_is_retried_with_growing_delays_then_paused_until_retry()
    {
        var attempts = new ConcurrentQueue<DateTimeOffset>();
        _client.Fail = c =>
        {
            attempts.Enqueue(_time.GetUtcNow());
            return UsbipdErrorKind.DeviceBusy;
        };
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial);

        await UntilAsync(rule, AutoAttachStatus.Paused);
        State(rule).Error!.Kind.Should().Be(UsbipdErrorKind.DeviceBusy);
        var times = attempts.ToArray();
        times.Should().HaveCount(4);
        (times[1] - times[0]).Should().BeCloseTo(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(1));
        (times[2] - times[1]).Should().BeCloseTo(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(1));
        (times[3] - times[2]).Should().BeCloseTo(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(1));
        _notices.Should().ContainSingle().Which.Kind.Should().Be(AutoAttachNoticeKind.Paused);

        // Not even plugging it in again resumes the rule.
        await PassTimeAsync(60);
        await UnplugAsync(Serial);
        await PassTimeAsync(10);
        await PlugAsync(Serial);
        await PassTimeAsync(10);
        attempts.Should().HaveCount(4);
        Status(rule).Should().Be(AutoAttachStatus.Paused);

        _client.Fail = _ => null;
        _service.Retry(rule.Id);
        await UntilAsync(rule, AutoAttachStatus.Attached);
    }

    [Fact]
    public async Task Device_that_keeps_dropping_the_connection_ends_paused()
    {
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial);
        for (var i = 1; i <= 4; i++)
        {
            await UntilAsync(() => _client.Count("attach") == i && Status(rule) == AutoAttachStatus.Attached);
            await LoseAsync();
        }

        await UntilAsync(rule, AutoAttachStatus.Paused);
        State(rule).Error!.Kind.Should().Be(UsbipdErrorKind.ConnectionLost);
        await PassTimeAsync(60);
        _client.Count("attach").Should().Be(4);
    }

    [Theory]
    [InlineData(UsbipdErrorKind.ElevationDeclined)]
    [InlineData(UsbipdErrorKind.AccessDenied)]
    public async Task Administrator_prompt_is_shown_only_once(UsbipdErrorKind kind)
    {
        _client.Fail = c => c == "bind" ? kind : null;
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial with { PersistedGuid = null });

        await UntilAsync(rule, AutoAttachStatus.Paused);
        await PassTimeAsync(60);

        _client.Calls.Should().Equal("bind 1-2");
    }

    [Fact]
    public async Task Stopped_service_is_not_held_against_the_rule()
    {
        _client.Fail = _ => UsbipdErrorKind.ServiceNotRunning;
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.Paused);

        _service.IsReady = false;
        _client.Fail = _ => null;
        await UntilAsync(rule, AutoAttachStatus.Inactive);
        _service.IsReady = true;

        await UntilAsync(rule, AutoAttachStatus.Attached);
    }

    [Fact]
    public async Task Input_device_needs_the_confirmation()
    {
        var rule = await StartAsync(Mouse);
        await PlugAsync(Mouse);
        await UntilAsync(rule, AutoAttachStatus.NeedsConfirmation);
        await PassTimeAsync(30);
        _client.Calls.Should().BeEmpty();

        Change(rule with { AllowInputDevice = true });
        await UntilAsync(rule, AutoAttachStatus.Attached);
    }

    [Fact]
    public async Task Pausing_auto_attach_stops_all_rules()
    {
        _settings.Update(s => s with { AutoAttachPaused = true });
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial);
        await PassTimeAsync(10);
        Status(rule).Should().Be(AutoAttachStatus.Inactive);
        _client.Calls.Should().BeEmpty();
        _service.IsActive.Should().BeFalse();

        _settings.Update(s => s with { AutoAttachPaused = false });
        await UntilAsync(rule, AutoAttachStatus.Attached);
    }

    [Fact]
    public async Task Several_devices_are_attached_one_after_another()
    {
        var second = Serial with { BusId = "1-7", InstanceId = @"USB\VID_0403&PID_6001\SERIAL02" };
        _client.Before = _ => Task.Delay(20, Ct);
        _client.Plug(Serial);
        _client.Plug(second);
        var rule = await StartAsync(Serial);
        var other = AutoAttachRule.CreateFor(second);
        _settings.Update(s => s with { AutoAttachRules = [.. s.AutoAttachRules, other] });

        await UntilAsync(rule, AutoAttachStatus.Attached);
        await UntilAsync(other, AutoAttachStatus.Attached);

        _client.Count("attach").Should().Be(2);
        _client.Overlapped.Should().BeFalse();
    }

    [Fact]
    public async Task Incompatible_hub_is_reported()
    {
        var rule = await StartAsync(Serial);
        await PlugAsync(Serial with { BusId = BusId.IncompatibleHub, PersistedGuid = null });
        await UntilAsync(rule, AutoAttachStatus.IncompatibleHub);
        _client.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Deleted_rule_does_nothing_and_leaves_the_device_attached()
    {
        var rule = await AttachedAsync();
        _settings.Update(s => s with { AutoAttachRules = [] });
        await PassTimeAsync(2);
        _state.Find(Serial.InstanceId)!.IsAttached.Should().BeTrue();

        await LoseAsync();
        await PassTimeAsync(20);
        _client.Count("attach").Should().Be(1);
        Status(rule).Should().Be(AutoAttachStatus.NotConnected);
    }

    private AutoAttachState State(AutoAttachRule rule) => _service.GetState(rule.Id);

    private AutoAttachStatus Status(AutoAttachRule rule) => State(rule).Status;

    private async Task<AutoAttachRule> StartAsync(UsbDevice device, Func<AutoAttachRule, AutoAttachRule>? change = null, bool isReady = true)
    {
        var rule = AutoAttachRule.CreateFor(device);
        rule = change?.Invoke(rule) ?? rule;
        _settings.Update(s => s with { AutoAttachRules = [rule] });
        await RefreshAsync();
        _service.IsReady = isReady;
        _service.Start();
        await PassTimeAsync(1);
        return rule;
    }

    private async Task<AutoAttachRule> AttachedAsync()
    {
        _client.Plug(Serial);
        var rule = await StartAsync(Serial);
        await UntilAsync(rule, AutoAttachStatus.Attached);
        return rule;
    }

    private void Change(AutoAttachRule rule) => _settings.Update(s => s with { AutoAttachRules = [rule] });

    private Task<DeviceChangeSet> RefreshAsync() => _state.RefreshAsync(Ct);

    private Task<DeviceChangeSet> PlugAsync(UsbDevice device)
    {
        _client.Plug(device);
        return RefreshAsync();
    }

    private Task<DeviceChangeSet> UnplugAsync(UsbDevice device)
    {
        _client.Unplug(device.InstanceId);
        return RefreshAsync();
    }

    /// <summary>The device detaches by itself.</summary>
    private Task<DeviceChangeSet> LoseAsync()
    {
        _client.Change(Serial.InstanceId, d => d with { ClientIPAddress = null });
        return RefreshAsync();
    }

    private Task UntilAsync(AutoAttachRule rule, AutoAttachStatus status) => UntilAsync(() => Status(rule) == status);

    /// <summary>Lets time pass until the condition is met.</summary>
    private async Task UntilAsync(Func<bool> condition)
    {
        var realTime = System.Diagnostics.Stopwatch.StartNew();
        while (!condition())
        {
            realTime.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(20), "the condition must be met in time");
            _time.Advance(TimeSpan.FromMilliseconds(100));
            await Task.Delay(2, Ct);
        }
    }

    private async Task PassTimeAsync(double seconds)
    {
        await Task.Delay(20, Ct);
        for (var passed = 0.0; passed < seconds; passed += 0.25)
        {
            _time.Advance(TimeSpan.FromSeconds(0.25));
            await Task.Delay(2, Ct);
        }

        await Task.Delay(20, Ct);
    }

    private sealed class WslSimulation : IWslStatusService, IWslStarter
    {
        private volatile bool _isRunning = true;
        private int _starts;

        public SettingsService? Settings { get; set; }

        public bool IsRunning
        {
            get => _isRunning;
            set => _isRunning = value;
        }

        public int Starts => Volatile.Read(ref _starts);

        public Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new WslStatus(true, ["Ubuntu"], IsRunning ? ["Ubuntu"] : []));

        public Task EnsureRunningAsync(CancellationToken cancellationToken)
        {
            if (Settings!.Current.StartWslAutomatically && !IsRunning)
            {
                Interlocked.Increment(ref _starts);
                IsRunning = true;
            }

            return Task.CompletedTask;
        }

        public Task StartAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
