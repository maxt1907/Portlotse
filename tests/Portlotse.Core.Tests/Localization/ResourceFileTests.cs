using System.Text.RegularExpressions;
using System.Xml.Linq;
using FluentAssertions;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Updates;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Localization;

/// <summary>
/// Guards the localization rules of AGENTS.md: every string exists in both languages, and every key used in
/// XAML (<c>x:Uid</c>) or code (<c>GetString</c>/<c>Format</c>/dynamic keys) is defined. Runs on Linux by reading
/// the app's source files.
/// </summary>
public partial class ResourceFileTests
{
    private static readonly string AppDirectory = Path.Combine(RepositoryRoot(), "src", "Portlotse.App");

    [Fact]
    public void Both_languages_define_the_same_keys()
    {
        Keys("en-US").Should().BeEquivalentTo(Keys("de-DE"));
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("de-DE")]
    public void No_value_is_empty(string language)
    {
        Values(language).Where(kv => string.IsNullOrWhiteSpace(kv.Value)).Select(kv => kv.Key).Should().BeEmpty();
    }

    [Fact]
    public void Format_placeholders_match_between_languages()
    {
        var en = Values("en-US");
        var de = Values("de-DE");
        foreach (var (key, value) in en)
        {
            Placeholders(de[key]).Should().BeEquivalentTo(Placeholders(value), $"'{key}' must use the same placeholders");
        }
    }

    [Fact]
    public void Every_xUid_in_xaml_has_strings()
    {
        var keys = Keys("en-US");
        var uids = Directory.EnumerateFiles(AppDirectory, "*.xaml", SearchOption.AllDirectories)
            .SelectMany(f => XUidRegex().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();

        uids.Should().NotBeEmpty();
        uids.Where(uid => !keys.Any(k => k.StartsWith(uid + ".", StringComparison.Ordinal))).Should().BeEmpty();
    }

    [Fact]
    public void Every_key_used_in_code_exists()
    {
        var keys = Keys("en-US");
        var used = Directory.EnumerateFiles(AppDirectory, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => CodeKeyRegex().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value))
            .Distinct()
            .ToList();

        used.AddRange(Directory.EnumerateFiles(AppDirectory, "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => ConfirmKeyRegex().Matches(File.ReadAllText(f)))
            .SelectMany(m => m.Groups[1].Captures.Select(c => c.Value)));

        used.Should().Contain("Confirm_ForceShareMessage");
        used.Should().BeSubsetOf(keys);
    }

    [Fact]
    public void Every_usbipd_error_and_device_state_is_localized()
    {
        var keys = Keys("en-US");
        Enum.GetNames<UsbipdErrorKind>().Select(n => "UsbipdError_" + n).Should().BeSubsetOf(keys);
        Enum.GetNames<UsbDeviceState>().Select(n => "DeviceState_" + n).Should().BeSubsetOf(keys);
    }

    [Fact]
    public void Every_update_error_is_localized() =>
        Enum.GetNames<UpdateErrorKind>().Select(n => "UpdateError_" + n).Should().BeSubsetOf(Keys("en-US"));

    [Fact]
    public void Every_auto_attach_state_and_match_type_is_localized()
    {
        var keys = Keys("en-US");
        Enum.GetNames<AutoAttachStatus>().Select(n => "AutoAttachStatus_" + n).Should().BeSubsetOf(keys);
        Enum.GetNames<RuleMatchType>().SelectMany(n => new[] { "RuleMatch_" + n, "RuleMatchReason_" + n }).Should().BeSubsetOf(keys);

        // The states that come with an error.
        keys.Should().Contain("AutoAttachError_" + AutoAttachStatus.Retrying);
        keys.Should().Contain("AutoAttachError_" + AutoAttachStatus.Paused);
    }

    private static HashSet<string> Keys(string language) => Values(language).Keys.ToHashSet(StringComparer.Ordinal);

    private static Dictionary<string, string> Values(string language) =>
        XDocument.Load(Path.Combine(AppDirectory, "Strings", language, "Resources.resw"))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? string.Empty, StringComparer.Ordinal);

    private static string[] Placeholders(string value) =>
        PlaceholderRegex().Matches(value).Select(m => m.Value).Distinct().Order(StringComparer.Ordinal).ToArray();

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Portlotse.sln")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Repository root not found.");
    }

    [GeneratedRegex("x:Uid=\"([^\"]+)\"")]
    private static partial Regex XUidRegex();

    [GeneratedRegex("""(?:GetString|Format)\("([A-Za-z0-9_]+)"[,)]""")]
    private static partial Regex CodeKeyRegex();

    [GeneratedRegex("""ConfirmAsync\((?:"([A-Za-z0-9_]+)",\s*)+""")]
    private static partial Regex ConfirmKeyRegex();

    [GeneratedRegex(@"\{[0-9]+(?:[,:][^}]*)?\}")]
    private static partial Regex PlaceholderRegex();
}
