using FluentAssertions;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;
using Xunit;

namespace Portlotse.Core.Tests.Startup;

public class CommandLineOptionsTests
{
    [Fact]
    public void Empty_command_line_has_defaults()
    {
        var options = CommandLineOptions.Parse([]);

        options.Demo.Should().BeFalse();
        options.Minimized.Should().BeFalse();
        options.Verbose.Should().BeFalse();
        options.CaptureFolder.Should().BeNull();
        options.DemoStatus.Should().Be(PrerequisiteStatus.Ok);
        options.Unknown.Should().BeEmpty();
        options.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Parses_all_options_case_insensitively()
    {
        var options = CommandLineOptions.Parse(["--DEMO", "--minimized", "--Verbose", "--capture", @"C:\shots", "--demo-status", "servicestopped"]);

        options.Demo.Should().BeTrue();
        options.Minimized.Should().BeTrue();
        options.Verbose.Should().BeTrue();
        options.CaptureFolder.Should().Be(@"C:\shots");
        options.DemoStatus.Should().Be(PrerequisiteStatus.ServiceStopped);
        options.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Wsl_runs_in_the_demo_by_default()
    {
        CommandLineOptions.Parse(["--demo"]).DemoWslStopped.Should().BeFalse();
        CommandLineOptions.Parse(["--demo", "--demo-wsl-stopped"]).DemoWslStopped.Should().BeTrue();
    }

    [Fact]
    public void Demo_update_is_off_by_default()
    {
        CommandLineOptions.Parse(["--demo"]).DemoUpdate.Should().BeFalse();
        CommandLineOptions.Parse(["--demo", "--demo-update"]).DemoUpdate.Should().BeTrue();
    }

    [Fact]
    public void Capture_requires_demo()
    {
        var options = CommandLineOptions.Parse(["--capture", "out"]);

        options.CaptureFolder.Should().BeNull();
        options.Errors.Should().ContainSingle().Which.Should().Contain("--demo");
    }

    [Fact]
    public void Capture_without_folder_is_an_error()
    {
        var options = CommandLineOptions.Parse(["--demo", "--capture", "--minimized"]);

        options.CaptureFolder.Should().BeNull();
        options.Minimized.Should().BeTrue();
        options.Errors.Should().ContainSingle();
    }

    [Fact]
    public void Capture_language_is_optional()
    {
        CommandLineOptions.Parse(["--demo", "--capture", "out"]).CaptureLanguage.Should().BeNull();
        CommandLineOptions.Parse(["--demo", "--capture", "out", "--capture-language", "german"]).CaptureLanguage.Should().Be(AppLanguage.German);
    }

    [Theory]
    [InlineData("System")]
    [InlineData("fr")]
    [InlineData("7")]
    public void Invalid_capture_language_is_an_error(string value)
    {
        var options = CommandLineOptions.Parse(["--demo", "--capture", "out", "--capture-language", value]);

        options.CaptureLanguage.Should().BeNull();
        options.Errors.Should().ContainSingle();
    }

    [Fact]
    public void Exit_is_recognized_in_the_command_line_of_another_process()
    {
        CommandLineOptions.Parse(["--exit"]).Exit.Should().BeTrue();
        CommandLineOptions.IsExitRequest("\"C:\\My apps\\Portlotse.exe\" --demo --Exit").Should().BeTrue();
        CommandLineOptions.IsExitRequest("C:\\apps\\--exit\\Portlotse.exe --demo").Should().BeFalse();
        CommandLineOptions.IsExitRequest(null).Should().BeFalse();
    }

    [Theory]
    [InlineData("bogus")]
    [InlineData("42")]
    public void Invalid_demo_status_is_an_error(string value)
    {
        var options = CommandLineOptions.Parse(["--demo", "--demo-status", value]);

        options.DemoStatus.Should().Be(PrerequisiteStatus.Ok);
        options.Errors.Should().ContainSingle();
    }

    [Fact]
    public void Unknown_arguments_are_collected()
    {
        CommandLineOptions.Parse(["--what", "x"]).Unknown.Should().Equal("--what", "x");
    }

    [Fact]
    public void Restart_keeps_the_arguments_but_shows_the_window()
    {
        CommandLineOptions.RestartArguments(["--demo", "--Minimized", "--capture", "C:\\my shots"])
            .Should().Be("--demo --capture \"C:\\my shots\"");
    }

    [Fact]
    public void A_clicked_notification_is_no_unknown_argument()
    {
        string[] args = ["--demo", "----AppNotificationActivated:", "-Embedding"];

        CommandLineOptions.Parse(args).Unknown.Should().BeEmpty();
        CommandLineOptions.RestartArguments(args).Should().Be("--demo");
    }
}
