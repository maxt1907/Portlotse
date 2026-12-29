using FluentAssertions;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class VidPidAndBusIdTests
{
    [Theory]
    [InlineData("1a86:7523", 0x1A86, 0x7523)]
    [InlineData("1A86:7523", 0x1A86, 0x7523)]
    [InlineData(" 0483:3748 ", 0x0483, 0x3748)]
    public void VidPid_parses_and_formats_lower_case(string text, int vid, int pid)
    {
        VidPid.TryParse(text, out var value).Should().BeTrue();

        value.Should().Be(new VidPid((ushort)vid, (ushort)pid));
        value.ToString().Should().Be(text.Trim().ToLowerInvariant());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("1a86-7523")]
    [InlineData("1a8:7523")]
    [InlineData("1a86:75234")]
    [InlineData("xyzw:7523")]
    public void VidPid_rejects_invalid_text(string? text)
    {
        VidPid.TryParse(text, out _).Should().BeFalse();
    }

    [Theory]
    [InlineData(@"USB\VID_0483&PID_3748\SER", true)]
    [InlineData(@"USB\VID_0483&PID_3748&MI_00\6&1", true)]
    [InlineData(@"USB\VID_0483&PID_37489\SER", false)]
    [InlineData(@"HID\FOO", false)]
    public void VidPid_from_instance_id(string instanceId, bool expected)
    {
        VidPid.TryParseInstanceId(instanceId, out var value).Should().Be(expected);
        if (expected)
        {
            value.Should().Be(new VidPid(0x0483, 0x3748));
        }
    }

    [Theory]
    [InlineData("1-3", true)]
    [InlineData("12-99", true)]
    [InlineData("0-1", false)]
    [InlineData("1-03", false)]
    [InlineData("100-1", false)]
    [InlineData("IncompatibleHub", false)]
    [InlineData("1-3 --force", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void BusId_validation(string? busId, bool valid)
    {
        BusId.IsValid(busId).Should().Be(valid);
    }
}
