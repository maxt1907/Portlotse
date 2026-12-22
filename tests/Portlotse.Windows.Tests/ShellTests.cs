using System.ComponentModel;
using FluentAssertions;
using Microsoft.Win32;
using Portlotse.Windows.Shell;
using Portlotse.Windows.Startup;
using Portlotse.Windows.Updates;
using Xunit;

namespace Portlotse.Windows.Tests;

public class ShellTests
{
    [Fact]
    public void Autostart_entry_is_written_read_and_removed()
    {
        // A key of its own: the test must not touch the real autostart entries.
        var path = @"Software\Portlotse.Tests." + Guid.NewGuid().ToString("N");
        try
        {
            var autostart = new RegistryAutostartService(path);
            autostart.GetCommand().Should().BeNull();
            autostart.Remove();

            autostart.SetCommand("\"C:\\Program Files\\Portlotse\\Portlotse.exe\" --minimized");
            autostart.GetCommand().Should().Be("\"C:\\Program Files\\Portlotse\\Portlotse.exe\" --minimized");

            autostart.Remove();
            autostart.GetCommand().Should().BeNull();
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Install_folder_is_read()
    {
        var path = @"Software\Portlotse.Tests." + Guid.NewGuid().ToString("N");
        try
        {
            var installation = new RegistryInstallationSource(path);
            installation.GetInstallFolder().Should().BeNull();

            using (var key = Registry.CurrentUser.CreateSubKey(path))
            {
                key.SetValue("InstallLocation", @"C:\Apps\Portlotse\");
            }

            installation.GetInstallFolder().Should().Be(@"C:\Apps\Portlotse\");
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Tray_icon_is_loaded_from_the_app_icon()
    {
        using var icon = TrayIconImage.Load(Path.Combine(AppContext.BaseDirectory, "app-icon.ico"));

        icon.Handle.Should().NotBe(0);
    }

    [Fact]
    public void Missing_icon_file_throws()
    {
        var act = () => TrayIconImage.Load(Path.Combine(AppContext.BaseDirectory, "missing.ico"));

        act.Should().Throw<Win32Exception>();
    }

    [Fact]
    public void Process_language_is_accepted() => ProcessLanguage.Set("en-US").Should().BeTrue();

    [Fact]
    public void Unknown_window_and_monitor_have_the_default_scale()
    {
        NativeWindow.GetWindowScale(0).Should().Be(1);
        NativeWindow.GetMonitorScale(0).Should().Be(1);
    }
}
