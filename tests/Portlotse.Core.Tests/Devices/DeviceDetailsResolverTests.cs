using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Demo;
using Portlotse.Core.Devices;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceDetailsResolverTests
{
    private static readonly UsbDevice Stick = new()
    {
        BusId = "1-1",
        Description = "USB Mass Storage Device",
        InstanceId = @"USB\VID_0781&PID_5581\SERIAL01",
    };

    private readonly Provider _provider = new();
    private readonly FakeTimeProvider _time = new();
    private readonly DeviceDetailsResolver _resolver;

    public DeviceDetailsResolverTests()
    {
        _resolver = new DeviceDetailsResolver(_provider, new UsbVendors(() => new StringReader("0781  SanDisk Corp.\n")), _time);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<UsbDevice> ResolveAsync(UsbDevice device) => (await _resolver.AddDetailsAsync([device], Ct)).Single();

    [Fact]
    public async Task The_reported_name_wins_over_the_one_from_usbipd()
    {
        _provider.Result = () => Task.FromResult<string?>("Ultra");

        var device = await ResolveAsync(Stick);

        device.Should().Be(Stick with { ReportedName = "Ultra", Vendor = "SanDisk Corp." });
        device.DisplayName.Should().Be("Ultra");
        AutoAttachRule.CreateFor(device).DeviceName.Should().Be("Ultra");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" \0 ")]
    public async Task Without_a_reported_name_the_one_from_usbipd_is_used(string? reported)
    {
        _provider.Result = () => Task.FromResult(reported);

        var device = await ResolveAsync(Stick);

        device.ReportedName.Should().BeNull();
        device.DisplayName.Should().Be("USB Mass Storage Device");
        (device with { Description = string.Empty }).DisplayName.Should().Be(Stick.InstanceId);
    }

    [Fact]
    public async Task An_unknown_vendor_is_omitted()
    {
        (await ResolveAsync(Stick with { InstanceId = @"USB\VID_FFFF&PID_0001\1" })).Vendor.Should().BeNull();
        (await ResolveAsync(Stick with { InstanceId = @"USB\OTHER\1" })).Vendor.Should().BeNull();
    }

    [Fact]
    public async Task The_name_is_looked_up_once_until_the_device_is_plugged_in_again()
    {
        var name = "Old firmware";
        _provider.Result = () => Task.FromResult<string?>(name);
        await ResolveAsync(Stick);
        await ResolveAsync(Stick);
        _provider.Calls.Should().Be(1);

        name = "New firmware";
        (await ResolveAsync(Stick with { BusId = null })).ReportedName.Should().Be("Old firmware");
        (await ResolveAsync(Stick)).ReportedName.Should().Be("New firmware");
        _provider.Calls.Should().Be(2);

        // Forgotten once usbipd does not list it any more.
        await _resolver.AddDetailsAsync([], Ct);
        await ResolveAsync(Stick);
        _provider.Calls.Should().Be(3);
    }

    [Fact]
    public async Task A_device_attached_at_first_gets_its_name_when_it_is_detached()
    {
        _provider.Result = () => Task.FromResult<string?>(null);
        (await ResolveAsync(Stick with { ClientIPAddress = "172.20.0.2" })).ReportedName.Should().BeNull();

        _provider.Result = () => Task.FromResult<string?>("Ultra");
        (await ResolveAsync(Stick)).ReportedName.Should().Be("Ultra");

        // Windows may lose it again while the device is attached.
        _provider.Result = () => Task.FromResult<string?>(null);
        (await ResolveAsync(Stick with { ClientIPAddress = "172.20.0.2" })).ReportedName.Should().Be("Ultra");
        (await ResolveAsync(Stick)).ReportedName.Should().Be("Ultra");
    }

    [Fact]
    public async Task A_hanging_lookup_delays_the_list_only_once()
    {
        var lookup = new TaskCompletionSource<string?>();
        _provider.Result = () => lookup.Task;

        var first = ResolveAsync(Stick);
        while (!first.IsCompleted)
        {
            _time.Advance(DeviceDetailsResolver.Timeout);
            await Task.Delay(10, Ct);
        }

        (await first).DisplayName.Should().Be("USB Mass Storage Device");
        (await ResolveAsync(Stick)).ReportedName.Should().BeNull();
        _provider.Calls.Should().Be(1);

        lookup.SetResult("Ultra");
        // The continuation of the lookup may still be running.
        UsbDevice device;
        while ((device = await ResolveAsync(Stick)).ReportedName is null)
        {
            await Task.Delay(10, Ct);
        }

        device.ReportedName.Should().Be("Ultra");
        _provider.Calls.Should().Be(1);
    }

    [Fact]
    public async Task A_failing_lookup_does_not_break_the_list()
    {
        _provider.Result = () => throw new InvalidOperationException();
        (await ResolveAsync(Stick)).DisplayName.Should().Be("USB Mass Storage Device");
    }

    [Theory]
    [InlineData("  USB\t Serial \0", "USB Serial")]
    [InlineData("A\u202EB\u200B", "AB")]
    [InlineData("Gerät für Prüfung", "Gerät für Prüfung")]
    public void Names_from_the_firmware_are_cleaned(string name, string expected) =>
        DeviceDetailsResolver.Clean(name).Should().Be(expected);

    [Fact]
    public async Task The_device_list_contains_the_details()
    {
        _provider.Result = () => Task.FromResult<string?>("Ultra");
        using var service = new DeviceStateService(new StubClient { State = () => [Stick] }, details: _resolver);

        (await service.RefreshAsync(Ct)).Added.Should().ContainSingle().Which.DisplayName.Should().Be("Ultra");
        (await service.RefreshAsync(Ct)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task The_demo_reports_names_of_its_devices()
    {
        var resolver = new DeviceDetailsResolver(new DemoReportedNameProvider(), new UsbVendors(() => TextReader.Null), _time);

        var devices = await resolver.AddDetailsAsync(FakeUsbipdClient.SampleDevices(), Ct);

        devices.Count(d => d.ReportedName is not null).Should().Be(4);
    }

    private sealed class Provider : IReportedNameProvider
    {
        public Func<Task<string?>> Result { get; set; } = () => Task.FromResult<string?>(null);

        public int Calls { get; private set; }

        public Task<string?> GetAsync(string instanceId, CancellationToken cancellationToken)
        {
            Calls++;
            return Result();
        }
    }
}
