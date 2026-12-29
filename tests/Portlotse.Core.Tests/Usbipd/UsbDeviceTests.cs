using FluentAssertions;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class UsbDeviceTests
{
    [Theory]
    [InlineData("USB-SERIAL CH340 (COM3)", "COM3")]
    [InlineData("Serielles USB-Gerät (COM12)", "COM12")]
    [InlineData("USB Serial Device (COM5), USB JTAG/serial debug unit, USB Serial Device (COM7)", "COM5, COM7")]
    [InlineData("USB Serial Device (COM5), USB Serial Device (COM5)", "COM5")]
    [InlineData("USB Serial Device", null)]
    [InlineData("COMPOSITE (COM)", null)]
    [InlineData("", null)]
    public void COM_ports_come_from_the_description(string description, string? expected) =>
        new UsbDevice { InstanceId = @"USB\VID_1A86&PID_7523\1", Description = description, ReportedName = "USB Serial" }
            .ComPorts.Should().Be(expected);
}
