using FluentAssertions;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.Settings;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    private string SettingsPath => _directory.File("settings.json");

    public void Dispose() => _directory.Dispose();

    [Fact]
    public void Missing_file_gives_defaults_and_is_not_created()
    {
        using (var service = new SettingsService(SettingsPath))
        {
            service.Current.Should().Be(new AppSettings());
            service.Current.PollingIntervalSeconds.Should().Be(5);
            service.Current.MinimizeToTray.Should().BeTrue();
            service.Current.StartMinimized.Should().BeTrue();
            service.Current.StartWslAutomatically.Should().BeFalse();
        }

        File.Exists(SettingsPath).Should().BeFalse();
    }

    [Fact]
    public void Settings_in_memory_can_be_changed_but_are_not_saved()
    {
        using var service = new SettingsService(new AppSettings { Theme = AppTheme.Dark });
        var failures = 0;
        service.SaveFailed += (_, _) => failures++;

        service.Update(s => s with { Language = AppLanguage.German });
        service.Flush();

        service.Current.Should().Be(new AppSettings { Theme = AppTheme.Dark, Language = AppLanguage.German });
        failures.Should().Be(0);
    }

    [Fact]
    public void Changes_survive_a_restart()
    {
        AppSettings expected;
        using (var service = new SettingsService(SettingsPath))
        {
            var raised = 0;
            service.Changed += (_, _) => raised++;
            service.Update(s => s with { Language = AppLanguage.German, Theme = AppTheme.Dark, PollingIntervalSeconds = 10 });
            service.Update(s => s with { MinimizeToTray = false, Window = new WindowPlacement(-5, 10, 800.5, 600, true) });
            service.Update(s => s with { MinimizeToTray = false });
            raised.Should().Be(2, "the last update changed nothing");
            expected = service.Current;
        }

        using var reloaded = new SettingsService(SettingsPath);
        reloaded.Current.Should().Be(expected);
        File.ReadAllText(SettingsPath).Should().Contain("\"language\": \"German\"").And.Contain("\"schemaVersion\": 1");
        File.Exists(SettingsPath + ".tmp").Should().BeFalse();
    }

    [Fact]
    public void Missing_fields_keep_their_defaults()
    {
        File.WriteAllText(SettingsPath, """{ "theme": "Light" }""");

        using var service = new SettingsService(SettingsPath);

        service.Current.Should().Be(new AppSettings { Theme = AppTheme.Light });
    }

    [Fact]
    public void Unknown_fields_are_kept_when_saving()
    {
        File.WriteAllText(SettingsPath, """{ "schemaVersion": 2, "somethingNew": [ { "vidPid": "0403:6001" } ] }""");

        using (var service = new SettingsService(SettingsPath))
        {
            service.Update(s => s with { Theme = AppTheme.Dark });
        }

        File.ReadAllText(SettingsPath).Should().Contain("0403:6001").And.Contain("\"schemaVersion\": 2").And.Contain("Dark");
    }

    [Fact]
    public void Invalid_values_do_not_affect_the_others()
    {
        File.WriteAllText(SettingsPath, """
            { "language": "Klingon", "theme": 7, "pollingIntervalSeconds": 0, "startWslAutomatically": true,
              "window": { "x": 0, "y": 0, "width": -1, "height": 500, "isMaximized": false } }
            """);

        using var service = new SettingsService(SettingsPath);

        service.Current.Should().Be(new AppSettings { PollingIntervalSeconds = 1, StartWslAutomatically = true });
    }

    [Fact]
    public void Rules_and_aliases_survive_a_restart()
    {
        var rule = new AutoAttachRule { VidPid = "0403:6001", Serial = "SERIAL01", InstanceId = @"USB\VID_0403&PID_6001\SERIAL01", Enabled = false };
        var alias = new DeviceAlias(@"USB\VID_0403&PID_6001\SERIAL01", "Switch console");
        using (var service = new SettingsService(SettingsPath))
        {
            service.Current.ShowNotifications.Should().BeTrue();
            service.Update(s => s with { AutoAttachRules = [rule], DeviceAliases = [alias], AutoAttachPaused = true });
        }

        using var reloaded = new SettingsService(SettingsPath);
        reloaded.Current.AutoAttachRules.Should().Equal(rule);
        reloaded.Current.DeviceAliases.Should().Equal(alias);
        reloaded.Current.AutoAttachPaused.Should().BeTrue();
        File.ReadAllText(SettingsPath).Should().Contain("\"serial\": \"SERIAL01\"").And.NotContain("matchType").And.NotContain("isValid");
    }

    [Fact]
    public void Broken_rules_and_aliases_are_skipped()
    {
        File.WriteAllText(SettingsPath, """
            { "theme": "Dark",
              "autoAttachRules": [ 5, null, { "vidPid": "0403:6001" }, { "vidPid": 1 }, { "vidPid": "0403:6001", "serial": "A" } ],
              "deviceAliases": [ { "name": "no device" }, { "instanceId": "X", "name": "Y" }, { "instanceId": "x", "name": "Z" } ] }
            """);

        using var service = new SettingsService(SettingsPath);

        service.Current.Theme.Should().Be(AppTheme.Dark);
        service.Current.AutoAttachRules.Should().ContainSingle().Which.Serial.Should().Be("A");
        service.Current.DeviceAliases.Should().Equal(new DeviceAlias("X", "Y"));
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"text\"")]
    [InlineData("[]")]
    public void Lists_of_the_wrong_type_are_empty(string value)
    {
        File.WriteAllText(SettingsPath, $$"""{ "autoAttachRules": {{value}}, "deviceAliases": {{value}} }""");

        using var service = new SettingsService(SettingsPath);

        service.Current.Should().Be(new AppSettings());
    }

    [Fact]
    public void Broken_file_is_kept_aside()
    {
        File.WriteAllText(SettingsPath, "{ \"theme\": ");

        using var service = new SettingsService(SettingsPath);

        service.Current.Should().Be(new AppSettings());
        File.ReadAllText(SettingsPath + ".bad").Should().Be("{ \"theme\": ");
    }

    [Fact]
    public void Failing_to_save_is_reported()
    {
        // A directory in place of the file makes every write fail, also for root.
        Directory.CreateDirectory(SettingsPath);
        using var service = new SettingsService(SettingsPath);
        var failed = new ManualResetEventSlim();
        service.SaveFailed += (_, _) => failed.Set();

        service.Update(s => s with { Theme = AppTheme.Dark });

        failed.Wait(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).Should().BeTrue();
        service.Current.Theme.Should().Be(AppTheme.Dark);
    }
}
