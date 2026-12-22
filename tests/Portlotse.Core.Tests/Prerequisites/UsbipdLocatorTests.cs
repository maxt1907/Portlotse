using FluentAssertions;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.Prerequisites;

public class UsbipdLocatorTests
{
    private const string Default = @"C:\Program Files\usbipd-win\usbipd.exe";

    [Fact]
    public void Prefers_ProgramW6432_install_folder()
    {
        var env = new FakeSystemEnvironment()
            .Set("ProgramW6432", @"C:\Program Files")
            .Set("ProgramFiles", @"C:\Program Files (x86)")
            .Set("PATH", @"C:\tools")
            .WithFile(Default)
            .WithFile(@"C:\tools\usbipd.exe");

        new UsbipdLocator(env).Locate().Should().Be(Default);
    }

    [Fact]
    public void Falls_back_to_ProgramFiles_when_ProgramW6432_is_unset()
    {
        var env = new FakeSystemEnvironment().Set("ProgramFiles", @"C:\Program Files").WithFile(Default);

        new UsbipdLocator(env).Locate().Should().Be(Default);
    }

    [Fact]
    public void Searches_process_PATH()
    {
        var env = new FakeSystemEnvironment()
            .Set("ProgramW6432", @"C:\Program Files")
            .Set("PATH", @"C:\Windows;D:\usbipd\")
            .WithFile(@"D:\usbipd\usbipd.exe");

        new UsbipdLocator(env).Locate().Should().Be(@"D:\usbipd\usbipd.exe");
    }

    [Fact]
    public void Searches_machine_PATH_because_process_PATH_is_stale_after_install()
    {
        var env = new FakeSystemEnvironment()
            .Set("PATH", @"C:\Windows")
            .Set("PATH", @"C:\Windows;E:\apps\usbipd-win", EnvironmentVariableTarget.Machine)
            .WithFile(@"E:\apps\usbipd-win\usbipd.exe");

        new UsbipdLocator(env).Locate().Should().Be(@"E:\apps\usbipd-win\usbipd.exe");
    }

    [Fact]
    public void Expands_variables_in_registry_PATH_entries()
    {
        var env = new FakeSystemEnvironment()
            .Set("LOCALAPPDATA", @"C:\Users\me\AppData\Local")
            .Set("PATH", @"%LOCALAPPDATA%\usbipd;%UNKNOWN%\x", EnvironmentVariableTarget.User)
            .WithFile(@"C:\Users\me\AppData\Local\usbipd\usbipd.exe");

        var locator = new UsbipdLocator(env);

        locator.Locate().Should().Be(@"C:\Users\me\AppData\Local\usbipd\usbipd.exe");
        locator.Candidates().Should().Contain(@"%UNKNOWN%\x\usbipd.exe");
    }

    [Fact]
    public void Returns_null_when_not_installed()
    {
        var env = new FakeSystemEnvironment().Set("ProgramW6432", @"C:\Program Files").Set("PATH", @"C:\Windows");

        new UsbipdLocator(env).Locate().Should().BeNull();
    }

    [Fact]
    public void Candidates_contain_no_duplicates()
    {
        var env = new FakeSystemEnvironment()
            .Set("ProgramW6432", @"C:\Program Files")
            .Set("ProgramFiles", @"C:\Program Files")
            .Set("PATH", @"C:\Program Files\usbipd-win\")
            .Set("PATH", @"c:\program files\usbipd-win", EnvironmentVariableTarget.Machine);

        new UsbipdLocator(env).Candidates().Should().ContainSingle();
    }
}
