using FluentAssertions;
using Portlotse.Core.Devices;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class InputDeviceHeuristicTests
{
    [Theory]
    [InlineData("USB Input Device", true)]
    [InlineData("USB-Eingabegerät, Microsoft Usbccid-Smartcardleser (WUDF)", true)]
    [InlineData("HID Keyboard Device", true)]
    [InlineData("HID-Tastatur", true)]
    [InlineData("USB Optical Mouse", true)]
    [InlineData("Logitech USB Receiver", true)]
    [InlineData("Xbox 360 Controller for Windows", true)]
    [InlineData("Generic USB Hub", true)]
    [InlineData("Goodix MOC Fingerprint", true)]
    [InlineData("Synaptics Fingerabdrucksensor", true)]
    [InlineData("USB-SERIAL CH340 (COM3)", false)]
    [InlineData("Arduino Uno (COM4)", false)]
    [InlineData("STM32 STLink", false)]
    [InlineData("GitHub Token", false)]
    [InlineData("Unknown device", false)]
    public void Recognizes_input_devices_and_hubs_by_description(string description, bool expected)
    {
        var device = new UsbDevice { InstanceId = @"USB\VID_0000&PID_0000\1", Description = description };

        InputDeviceHeuristic.IsInputDeviceOrHub(device).Should().Be(expected);
    }
}
