using FluentAssertions;
using Portlotse.Core.Settings;
using Xunit;

namespace Portlotse.Core.Tests.Settings;

public class LanguageResolverTests
{
    [Theory]
    [InlineData(AppLanguage.System, "de-DE", "de-DE")]
    [InlineData(AppLanguage.System, "de-AT", "de-DE")]
    [InlineData(AppLanguage.System, "DE", "de-DE")]
    [InlineData(AppLanguage.System, "en-GB", "en-US")]
    [InlineData(AppLanguage.System, "fr-FR", "en-US")]
    [InlineData(AppLanguage.System, "den-CA", "en-US")] // Slave, not German
    [InlineData(AppLanguage.System, "", "en-US")]
    [InlineData(AppLanguage.System, null, "en-US")]
    [InlineData(AppLanguage.English, "de-DE", "en-US")]
    [InlineData(AppLanguage.German, "fr-FR", "de-DE")]
    public void Resolves_to_a_supported_language(AppLanguage setting, string? displayLanguage, string expected)
    {
        LanguageResolver.Resolve(setting, displayLanguage).Should().Be(expected);
    }
}
