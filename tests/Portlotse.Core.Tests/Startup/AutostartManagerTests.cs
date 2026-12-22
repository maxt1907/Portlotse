using FluentAssertions;
using Portlotse.Core.Demo;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.Startup;

public sealed class AutostartManagerTests : IDisposable
{
    private const string Executable = @"C:\Apps\Portlotse 2\Portlotse.exe";

    private readonly TemporaryDirectory _directory = new();
    private readonly DemoAutostartService _entry = new();
    private readonly SettingsService _settings;
    private readonly AutostartManager _manager;

    public AutostartManagerTests()
    {
        _settings = new SettingsService(_directory.File("settings.json"));
        _manager = new AutostartManager(_entry, _settings, Executable);
    }

    public void Dispose()
    {
        _settings.Dispose();
        _directory.Dispose();
    }

    [Fact]
    public void Enabling_writes_the_quoted_path_and_disabling_removes_it()
    {
        _manager.IsEnabled.Should().BeFalse();

        _manager.SetEnabled(true).Should().BeNull();
        _entry.GetCommand().Should().Be("\"C:\\Apps\\Portlotse 2\\Portlotse.exe\" --minimized");
        _manager.IsEnabled.Should().BeTrue();

        _manager.SetEnabled(false).Should().BeNull();
        _entry.GetCommand().Should().BeNull();
    }

    [Fact]
    public void Repair_updates_an_entry_of_an_old_version()
    {
        _entry.SetCommand("\"C:\\Apps\\Portlotse 1\\Portlotse.exe\" --minimized");

        _manager.Repair().Should().BeNull();

        _entry.GetCommand().Should().Contain("Portlotse 2");
    }

    [Fact]
    public void Repair_does_not_enable_autostart()
    {
        _manager.Repair().Should().BeNull();

        _entry.GetCommand().Should().BeNull();
    }

    [Fact]
    public void Repair_applies_the_start_minimized_setting()
    {
        _manager.SetEnabled(true);
        _settings.Update(s => s with { StartMinimized = false });

        _manager.Repair();

        _entry.GetCommand().Should().Be("\"C:\\Apps\\Portlotse 2\\Portlotse.exe\"");
    }

    [Fact]
    public void Denied_access_is_returned_as_an_error()
    {
        var manager = new AutostartManager(new DeniedAutostartService(), _settings, Executable);

        manager.IsEnabled.Should().BeFalse();
        manager.SetEnabled(true).Should().Be("denied");
        manager.Repair().Should().Be("denied");
    }

    private sealed class DeniedAutostartService : IAutostartService
    {
        public string? GetCommand() => throw new UnauthorizedAccessException("denied");

        public void SetCommand(string command) => throw new UnauthorizedAccessException("denied");

        public void Remove() => throw new UnauthorizedAccessException("denied");
    }
}
