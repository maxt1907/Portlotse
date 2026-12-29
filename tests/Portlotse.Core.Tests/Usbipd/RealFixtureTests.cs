using System.Text.Json;
using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

/// <summary>Real output of usbipd-win 5.3.0 on Windows 11, and whether the synthetic fixtures match its format.</summary>
public class RealFixtureTests
{
    private static readonly string Real = Fixture.Read("real/state-raw.json");
    private static readonly IReadOnlyList<UsbDevice> Devices = UsbipdOutputParser.ParseState(Real);

    [Fact]
    public void Raw_state_is_utf8_without_bom_and_with_crlf()
    {
        // Byte-exact (cmd redirection); .gitattributes must keep it.
        Real.Should().StartWith("{\r\n").And.EndWith("}", "usbipd writes no final line break");
        Real.Replace("\r\n", string.Empty, StringComparison.Ordinal).Should().NotContain("\n").And.NotContain("\r");
    }

    [Fact]
    public void Raw_version_is_ascii_with_a_final_crlf()
    {
        var version = Fixture.Read("real/version-raw.txt");

        version.Should().StartWith("5.3.0-54+Branch.master.").And.EndWith("\r\n");
        UsbipdOutputParser.TryParseVersion(version, out var parsed).Should().BeTrue();
        parsed.Should().Be(new Version(5, 3, 0));
    }

    [Fact]
    public void Umlauts_are_read_correctly()
    {
        Devices.Single(d => d.BusId == "14-3").Description.Should().Be("USB-Massenspeichergerät");
    }

    [Theory]
    [InlineData("real/state-raw.json")]
    [InlineData("real/version-raw.txt")]
    public async Task Process_runner_decodes_the_raw_bytes_unchanged(string fixture)
    {
        // Prints the captured bytes to a pipe, like usbipd does.
        var path = Fixture.Path(fixture);
        var (file, arguments) = OperatingSystem.IsWindows()
            ? ("cmd.exe", new[] { "/d", "/c", "type", path })
            : ("/bin/cat", [path]);

        var result = await new ProcessRunner().RunAsync(file, arguments, TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        result.StdOut.Should().Be(Fixture.Read(fixture));
    }

    [Fact]
    public void Output_saved_by_powershell_differs_only_in_the_garbled_names()
    {
        // Out-File added a BOM and decoded the UTF-8 bytes C3 A4 ("ä") with code page 850, where they are "├ñ".
        var powerShell = Fixture.Read("real/state.json");
        powerShell.Should().StartWith("\uFEFF{");

        UsbipdOutputParser.ParseState(powerShell.Replace("\u251C\u00F1", "ä", StringComparison.Ordinal))
            .Should().Equal(Devices);
    }

    [Fact]
    public void Every_real_device_is_parsed()
    {
        Devices.Should().HaveCount(17);
        Devices.Should().OnlyContain(d => d.VidPid != null && d.HasUsableBusId && d.Description.Length > 0);
        Devices.Select(d => d.InstanceId).Should().OnlyHaveUniqueItems();
        Devices.Where(d => d.State != UsbDeviceState.NotShared).Should().ContainSingle();
    }

    [Fact]
    public void Real_attached_device_has_all_fields()
    {
        Devices.Single(d => d.IsAttached).Should().Be(new UsbDevice
        {
            BusId = "9-1",
            ClientIPAddress = "172.21.82.124",
            Description = "USB Serial Converter",
            InstanceId = @"USB\VID_0403&PID_6001\TESTSERIAL01",
            PersistedGuid = new Guid("333412f3-9a7b-40f4-963f-0eb05a3b6680"),
            StubInstanceId = @"USB\VID_80EE&PID_CAFE\TESTSERIAL01",
        });
    }

    [Theory]
    [InlineData("15-1", "TESTSERIAL02")]
    [InlineData("14-4", null)] // C&3AD52A0&0&4
    [InlineData("1-10", null)] // 5&2E5ADBDC&0&10
    public void Serial_numbers_are_told_apart_from_generated_ids(string busId, string? serial)
    {
        Devices.Single(d => d.BusId == busId).SerialNumber.Should().Be(serial);
    }

    [Fact]
    public void Real_devices_are_sorted_by_instance_id()
    {
        Devices.Select(d => d.InstanceId).Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("state-mixed.json")]
    public void Synthetic_state_has_the_same_format_as_the_real_one(string synthetic)
    {
        Shape(Fixture.Read(synthetic)).Should().BeEquivalentTo(Shape(Real));

        Real.Split("\r\n")[..4].Select(l => l.Split(": ")[0])
            .Should().Equal(Fixture.Read(synthetic).Split("\r\n")[..4].Select(l => l.Split(": ")[0]));
    }

    /// <summary>Root properties, and the ordered properties of a device with the JSON types that occur.</summary>
    private static Dictionary<string, string> Shape(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        var devices = root.GetProperty("Devices").EnumerateArray().ToList();
        var order = devices.Select(d => string.Join(",", d.EnumerateObject().Select(p => p.Name))).Distinct();
        var result = new Dictionary<string, string>
        {
            ["root"] = string.Join(",", root.EnumerateObject().Select(p => p.Name)),
            ["order"] = string.Join(";", order),
        };
        foreach (var property in devices[0].EnumerateObject())
        {
            // BusId: only a disconnected device has null, which the real capture does not contain.
            var kinds = devices.Select(d => d.GetProperty(property.Name).ValueKind)
                .Select(k => k is JsonValueKind.True or JsonValueKind.False ? "Boolean" : k.ToString())
                .Where(k => property.Name != "BusId" || k != "Null");
            result[property.Name] = string.Join("|", kinds.Distinct().Order(StringComparer.Ordinal));
        }

        return result;
    }
}
