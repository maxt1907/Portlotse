using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class DeviceSearchTests
{
    private static readonly UsbDevice Device = new()
    {
        Description = "USB-SERIAL CH340 (COM3)",
        ReportedName = "USB Serial",
        Vendor = "QinHeng Electronics",
        InstanceId = @"USB\VID_1A86&PID_7523\5&FAKE0000&0&5",
    };

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("  ", true)]
    [InlineData("usb serial", true)]
    [InlineData("COM3", true)]
    [InlineData("qinheng", true)]
    [InlineData("1a86:7523", true)]
    [InlineData("1A86", true)]
    [InlineData(":7523", true)]
    [InlineData("ÜBUNG", true)]
    [InlineData(" switch  electronics ", true)]
    [InlineData("switch arduino", false)]
    [InlineData("0483", false)]
    [InlineData("FAKE0000", false)]
    public void Every_word_has_to_match_a_name_the_vendor_or_the_id(string? query, bool expected) =>
        DeviceSearch.Matches(query, Device, "Switch console (Übung)").Should().Be(expected);

    [Fact]
    public void Works_without_details() =>
        DeviceSearch.Matches("7523", Device with { ReportedName = null, Vendor = null }, alias: null).Should().BeTrue();
}
