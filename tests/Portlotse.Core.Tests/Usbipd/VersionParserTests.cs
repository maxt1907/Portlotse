using FluentAssertions;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class VersionParserTests
{
    [Fact]
    public void Real_version_is_parsed()
    {
        UsbipdOutputParser.TryParseVersion(Fixture.Read("real/version.txt"), out var version).Should().BeTrue();

        version.Should().Be(new Version(5, 3, 0));
    }

    [Theory]
    [InlineData("5.3.0", 5, 3, 0)]
    [InlineData("5.3.0\r\n", 5, 3, 0)]
    [InlineData("5.3.0\n", 5, 3, 0)]
    [InlineData("\uFEFF5.3.0\r\n", 5, 3, 0)]
    [InlineData("5.3.0+Branch.master.Sha.aa3db8b82c4cb5071fd31bc54211606c70886912", 5, 3, 0)]
    [InlineData("5.3.0-54+Branch.master.Sha.aa3db8b8.aa3db8b8", 5, 3, 0)]
    [InlineData("5.3.0+12.Branch.master.Sha.aa3db8b8", 5, 3, 0)]
    [InlineData("5.4.0-beta.3+Branch.develop.Sha.0123", 5, 4, 0)]
    [InlineData("usbipd-win 5.3.0", 5, 3, 0)]
    [InlineData("5.3", 5, 3, 0)]
    [InlineData("10.12.345", 10, 12, 345)]
    [InlineData("4.4.0", 4, 4, 0)]
    public void Version_formats_are_tolerated(string output, int major, int minor, int patch)
    {
        UsbipdOutputParser.TryParseVersion(output, out var version).Should().BeTrue();

        version.Should().Be(new Version(major, minor, patch));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("usbipd-win")]
    [InlineData("v5")]
    public void Unparseable_versions_are_rejected(string? output)
    {
        UsbipdOutputParser.TryParseVersion(output, out _).Should().BeFalse();
    }
}
