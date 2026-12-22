using FluentAssertions;
using Portlotse.Core.Devices;
using Xunit;

namespace Portlotse.Core.Tests.Devices;

public class UsbVendorsTests
{
    private const string Sample =
        "# Version: 2026.11.25\n"
        + "\n"
        + "# Syntax:\n"
        + "# vendor  vendor_name\n"
        + "0011  Unknown\n"
        + "\t7788  counterfeit flash drive\n"
        + "0483  STMicroelectronics\n"
        + "\t3748  ST-LINK/V2\n"
        + "\t\t0001  Interface\n"
        + "05ac  Apple, Inc.  \r\n"
        + "0a05  Unknown Manufacturer\n"
        + "ABCD  Upper case\n"
        + "beef\n"
        + "0483  Duplicate\n"
        + "C 03  Human Interface Device\n"
        + "\t01  Boot Interface Subclass\n"
        + "AT 0101  USB Streaming\n"
        + "L 0407  German\n";

    [Fact]
    public void Only_vendors_are_read()
    {
        var names = UsbVendors.Parse(new StringReader(Sample));

        names.Should().BeEquivalentTo(new Dictionary<ushort, string>
        {
            [0x0483] = "STMicroelectronics",
            [0x05AC] = "Apple, Inc.",
            [0xABCD] = "Upper case",
        });
    }

    [Fact]
    public async Task The_file_is_read_once_and_only_when_needed()
    {
        var count = 0;
        var vendors = new UsbVendors(() =>
        {
            Interlocked.Increment(ref count);
            return new StringReader(Sample);
        });
        count.Should().Be(0);

        await Task.WhenAll(vendors.GetAsync(), vendors.GetAsync());

        (await vendors.GetAsync()).Should().HaveCount(3);
        count.Should().Be(1);
    }

    [Fact]
    public async Task A_missing_file_means_no_names()
    {
        var vendors = new UsbVendors(() => throw new FileNotFoundException());

        (await vendors.GetAsync()).Should().BeEmpty();
    }

    /// <summary>Also checks a file the release workflow has just downloaded.</summary>
    [Fact]
    public async Task The_bundled_file_has_the_common_vendors()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "usb.ids");

        var names = await new UsbVendors(() => File.OpenText(path)).GetAsync();

        names.Count.Should().BeGreaterThan(3000);
        names[0x0403].Should().StartWith("Future Technology Devices");
        names[0x046D].Should().StartWith("Logitech");
        names[0x0483].Should().StartWith("STMicroelectronics");
        names[0x2341].Should().StartWith("Arduino");
        names.Values.Should().OnlyContain(n => n.Length < 200 && !n.Any(char.IsControl));
    }
}
