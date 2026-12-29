using FluentAssertions;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.AutoAttach;

public class AutoAttachRuleTests
{
    private static readonly IReadOnlyList<UsbDevice> Devices = UsbipdOutputParser.ParseState(Fixture.Read("real/state-raw.json"));

    [Fact]
    public void Rule_of_every_real_device_matches_only_that_device()
    {
        foreach (var device in Devices)
        {
            AutoAttachRule.CanCreateFor(device).Should().BeTrue();
            var rule = AutoAttachRule.CreateFor(device);

            rule.IsValid.Should().BeTrue();
            Devices.Where(rule.Matches).Should().Equal(device);
        }
    }

    [Theory]
    [InlineData("9-1", "0403:6001", RuleMatchType.SerialNumber, "TESTSERIAL01")]
    [InlineData("1-6", "0c45:6a11", RuleMatchType.Port, null)]
    public void Match_type_depends_on_a_real_serial_number(string busId, string vidPid, RuleMatchType type, string? serial)
    {
        var rule = AutoAttachRule.CreateFor(Devices.Single(d => d.BusId == busId));

        rule.VidPid.Should().Be(vidPid);
        rule.MatchType.Should().Be(type);
        rule.Serial.Should().Be(serial);
        rule.Enabled.Should().BeTrue();
        rule.AllowInputDevice.Should().BeFalse();
    }

    [Fact]
    public void Device_without_serial_number_is_not_recognized_at_another_port()
    {
        var device = Devices.Single(d => d.BusId == "1-6");
        var moved = device with { BusId = "1-7", InstanceId = @"USB\VID_0C45&PID_6A11\5&2E5ADBDC&0&7" };

        AutoAttachRule.CreateFor(device).Matches(moved).Should().BeFalse();
    }

    [Theory]
    [InlineData("0403:6001", null, null)]
    [InlineData("0403:6001", " ", "")]
    [InlineData("nonsense", "SERIAL", null)]
    public void Rule_that_could_match_anything_is_invalid(string vidPid, string? serial, string? instanceId)
    {
        var rule = new AutoAttachRule { VidPid = vidPid, Serial = serial, InstanceId = instanceId };

        rule.IsValid.Should().BeFalse();
        Devices.Should().NotContain(d => rule.Matches(d));
    }

    [Fact]
    public void Device_without_vid_and_pid_cannot_have_a_rule()
    {
        AutoAttachRule.CanCreateFor(new UsbDevice { InstanceId = @"USB\ROOT_HUB30\5&1" }).Should().BeFalse();
    }
}
