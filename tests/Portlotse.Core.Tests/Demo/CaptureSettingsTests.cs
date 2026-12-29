using FluentAssertions;
using Portlotse.Core.Demo;
using Portlotse.Core.Settings;
using Xunit;

namespace Portlotse.Core.Tests.Demo;

public class CaptureSettingsTests
{
    [Fact]
    public void No_rule_changes_the_sample_devices()
    {
        var settings = CaptureSettings.Create(AppLanguage.German);

        settings.Language.Should().Be(AppLanguage.German);
        settings.AutoAttachRules.Should().HaveCount(3).And.OnlyContain(r => r.IsValid);
        FakeUsbipdClient.SampleDevices()
            .Where(d => d.IsConnected && !d.IsAttached)
            .Where(d => settings.AutoAttachRules.Any(r => r.Enabled && r.Matches(d)))
            .Should().BeEmpty();
    }
}
