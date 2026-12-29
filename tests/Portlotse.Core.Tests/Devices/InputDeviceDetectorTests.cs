using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Devices;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class InputDeviceDetectorTests
{
    private sealed class Provider(Task<DeviceClassInfo?> result) : IDeviceClassProvider
    {
        public Task<DeviceClassInfo?> GetAsync(string instanceId, CancellationToken cancellationToken) => result;
    }

    private static UsbDevice Device(string description) =>
        new() { InstanceId = @"USB\VID_0000&PID_0000\1", Description = description };

    private static Task<bool> DetectAsync(DeviceClassInfo? info, string description) =>
        new InputDeviceDetector(new Provider(Task.FromResult(info)), TimeProvider.System)
            .IsInputDeviceOrHubAsync(Device(description), TestContext.Current.CancellationToken);

    [Theory]
    [InlineData("USB HIDClass Keyboard", "", true)]
    [InlineData("hidclass", "", true)]
    [InlineData("USB Mouse", "", true)]
    [InlineData("XnaComposite", "", true)]
    [InlineData("Biometric", @"USB\Class_FF", true)]
    [InlineData("USB", @"USB\Class_09&SubClass_00&Prot_01 USB\Class_09", true)]
    [InlineData("USB", @"USB\Class_03&SubClass_01&Prot_02", true)]
    [InlineData("Ports", @"USB\Class_02&SubClass_02&Prot_01", false)]
    [InlineData("USB Ports USBDevice", @"USB\COMPOSITE", false)]
    public async Task The_device_class_decides_regardless_of_the_name(string classes, string compatibleIds, bool expected)
    {
        var info = new DeviceClassInfo(
            classes.Split(' '), compatibleIds.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        (await DetectAsync(info, expected ? "Something" : "USB Keyboard Receiver")).Should().Be(expected);
    }

    [Theory]
    [InlineData("USB Input Device", true)]
    [InlineData("USB-SERIAL CH340 (COM3)", false)]
    public async Task The_name_is_the_fallback_for_an_unknown_class(string description, bool expected)
    {
        (await DetectAsync(null, description)).Should().Be(expected);
        (await DetectAsync(new DeviceClassInfo([], []), description)).Should().Be(expected);
    }

    [Fact]
    public async Task A_hanging_lookup_falls_back_to_the_name()
    {
        var time = new FakeTimeProvider();
        var detector = new InputDeviceDetector(new Provider(new TaskCompletionSource<DeviceClassInfo?>().Task), time);

        var result = detector.IsInputDeviceOrHubAsync(Device("USB Input Device"), TestContext.Current.CancellationToken);
        result.IsCompleted.Should().BeFalse();
        time.Advance(InputDeviceDetector.Timeout);

        (await result).Should().BeTrue();
    }
}
