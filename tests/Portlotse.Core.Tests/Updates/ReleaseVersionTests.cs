using FluentAssertions;
using Portlotse.Core.Updates;
using Xunit;

namespace Portlotse.Core.Tests.Updates;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("0.2.0", "0.1.0", true)]
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("0.1.0", "0.1.0", false)]
    [InlineData("0.1.0", "0.2.0", false)]
    [InlineData("0.1.1", "0.1.1-nightly.123+abc1234", true)]
    [InlineData("0.1.0", "0.1.1-nightly.123+abc1234", false)]
    [InlineData("0.1.0", "0.1.0+abc1234", false)]
    [InlineData("0.1.0", "0.0.0-dev", true)]
    [InlineData("0.1.1-nightly.2", "0.1.1-nightly.1", false)]
    [InlineData("0.1.1-nightly.2", "0.1.1", false)]
    public void Compares_versions(string candidate, string current, bool isNewer) =>
        Parse(candidate).IsNewerThan(Parse(current)).Should().Be(isNewer);

    [Theory]
    [InlineData("v1.2.3", false)]
    [InlineData("1.2.3", false)]
    [InlineData("1.2.3+abc-def", false)]
    [InlineData("1.2.3-nightly.4+abc", true)]
    public void Parses_tags_and_versions(string text, bool isPrerelease)
    {
        Parse(text).Should().Be(new ReleaseVersion(new Version(1, 2, 3), isPrerelease));
        Parse(text).ToString().Should().Be("1.2.3");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nightly")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1. 2.3")]
    [InlineData("1..3")]
    [InlineData("1.2.99999999999")]
    public void Rejects_everything_else(string? text) => ReleaseVersion.TryParse(text, out _).Should().BeFalse();

    private static ReleaseVersion Parse(string text) =>
        ReleaseVersion.TryParse(text, out var version) ? version : throw new FormatException(text);
}
