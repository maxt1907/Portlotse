using FluentAssertions;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class StateParserTests
{
    private static readonly string Mixed = Fixture.Read("state-mixed.json");

    [Fact]
    public void Fixtures_are_stored_with_crlf_and_without_bom()
    {
        // Guards .gitattributes: the tolerance tests below rely on the original bytes.
        Mixed.Should().Contain("\r\n").And.NotStartWith("\uFEFF");
    }

    [Fact]
    public void Empty_state_has_no_devices()
    {
        UsbipdOutputParser.ParseState(Fixture.Read("state-empty.json")).Should().BeEmpty();
    }

    [Fact]
    public void Mixed_state_contains_all_devices()
    {
        var devices = UsbipdOutputParser.ParseState(Mixed);

        devices.Should().HaveCount(6);
        devices.Select(d => d.InstanceId).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [InlineData(@"USB\VID_046D&PID_C52B\6&FAKE0000&0&1", UsbDeviceState.IncompatibleHub, "IncompatibleHub")]
    [InlineData(@"USB\VID_0483&PID_3748\FAKESERIAL0001", UsbDeviceState.Shared, "1-3")]
    [InlineData(@"USB\VID_0BDA&PID_0129\FAKESERIAL0003", UsbDeviceState.Shared, "1-5")]
    [InlineData(@"USB\VID_1050&PID_0407\5&FAKE0000&0&2", UsbDeviceState.NotShared, "1-2")]
    [InlineData(@"USB\VID_1A86&PID_7523\5&FAKE0000&0&4", UsbDeviceState.Attached, "1-4")]
    [InlineData(@"USB\VID_2341&PID_0043\FAKESERIAL0002", UsbDeviceState.Disconnected, null)]
    public void Mixed_state_derives_state_like_usbipd_list(string instanceId, UsbDeviceState state, string? busId)
    {
        var device = UsbipdOutputParser.ParseState(Mixed).Single(d => d.InstanceId == instanceId);

        device.State.Should().Be(state);
        device.BusId.Should().Be(busId);
    }

    [Fact]
    public void Attached_device_has_all_fields()
    {
        var device = UsbipdOutputParser.ParseState(Mixed).Single(d => d.BusId == "1-4");

        device.Should().BeEquivalentTo(new
        {
            ClientIPAddress = "172.20.0.2",
            Description = "USB-SERIAL CH340 (COM3)",
            IsForced = false,
            PersistedGuid = (Guid?)Guid.Parse("00000000-0000-4000-8000-000000000004"),
            StubInstanceId = @"USB\VID_80EE&PID_CAFE\FAKESTUB0004",
            IsBound = true,
            IsConnected = true,
            IsAttached = true,
            HasUsableBusId = true,
            VidPid = (VidPid?)new VidPid(0x1A86, 0x7523),
            SerialNumber = (string?)null,
        });
    }

    [Fact]
    public void Forced_and_non_ascii_values_are_read()
    {
        var devices = UsbipdOutputParser.ParseState(Mixed);

        devices.Single(d => d.BusId == "1-5").IsForced.Should().BeTrue();
        devices.Single(d => d.BusId == "1-2").Description
            .Should().Be("USB-Eingabegerät, Microsoft Usbccid-Smartcardleser (WUDF)");
    }

    [Fact]
    public void Incompatible_hub_bus_id_is_not_usable()
    {
        var device = UsbipdOutputParser.ParseState(Mixed).Single(d => d.State == UsbDeviceState.IncompatibleHub);

        device.IsConnected.Should().BeTrue();
        device.HasUsableBusId.Should().BeFalse();
    }

    [Fact]
    public void Serial_number_is_derived_from_instance_id_unless_generated_by_windows()
    {
        var devices = UsbipdOutputParser.ParseState(Mixed);

        devices.Single(d => d.BusId == "1-3").SerialNumber.Should().Be("FAKESERIAL0001");
        devices.Single(d => d.BusId == "1-2").SerialNumber.Should().BeNull();
    }

    public static TheoryData<string, string> Variants() => new()
    {
        { "crlf (original)", Mixed },
        { "lf", Fixture.WithLf(Mixed) },
        { "bom", Fixture.WithBom(Mixed) },
        { "bom + lf", Fixture.WithBom(Fixture.WithLf(Mixed)) },
        { "trailing newline", Mixed + "\r\n" },
        { "surrounding whitespace", "  \n" + Mixed + "\n\n  " },
        { "compact", System.Text.Json.JsonSerializer.Serialize(System.Text.Json.JsonDocument.Parse(Mixed).RootElement) },
    };

    [Theory]
    [MemberData(nameof(Variants))]
    public void Parser_tolerates_encoding_and_whitespace_variants(string variant, string json)
    {
        UsbipdOutputParser.ParseState(json).Should().BeEquivalentTo(UsbipdOutputParser.ParseState(Mixed), variant);
    }

    [Fact]
    public void Unknown_fields_and_property_name_casing_are_tolerated()
    {
        const string json = """
            {
              "SchemaVersion": 2,
              "devices": [
                { "busId": "2-1", "instanceId": "usb\\vid_1234&pid_abcd\\SN1", "description": "X", "NewField": { "a": [1] },
                  "persistedGuid": null, "isForced": false, "clientIPAddress": null, "stubInstanceId": null }
              ]
            }
            """;

        var device = UsbipdOutputParser.ParseState(json).Should().ContainSingle().Subject;

        device.InstanceId.Should().Be(@"USB\VID_1234&PID_ABCD\SN1");
        device.VidPid.Should().Be(new VidPid(0x1234, 0xABCD));
        device.State.Should().Be(UsbDeviceState.NotShared);
    }

    [Fact]
    public void Missing_optional_fields_default_safely()
    {
        var device = UsbipdOutputParser.ParseState("""{"Devices":[{"InstanceId":"USB\\VID_0001&PID_0002\\X"}]}""").Single();

        device.Description.Should().BeEmpty();
        device.IsForced.Should().BeFalse();
        device.State.Should().Be(UsbDeviceState.Disconnected);
    }

    [Fact]
    public void Devices_without_instance_id_and_null_entries_are_skipped()
    {
        UsbipdOutputParser.ParseState("""{"Devices":[null,{"BusId":"1-1"},{"InstanceId":""}]}""").Should().BeEmpty();
    }

    [Fact]
    public void Null_devices_array_means_no_devices()
    {
        UsbipdOutputParser.ParseState("""{"Devices":null}""").Should().BeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \r\n")]
    [InlineData("\uFEFF")]
    [InlineData("null")]
    [InlineData("{ \"Devices\": [")]
    [InlineData("usbipd: error: something")]
    public void Invalid_output_throws_typed_exception(string output)
    {
        var act = () => UsbipdOutputParser.ParseState(output);

        act.Should().Throw<UsbipdException>().Which.Kind.Should().Be(UsbipdErrorKind.InvalidOutput);
    }
}
