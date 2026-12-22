using FluentAssertions;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class ErrorParserTests
{
    // File, exit code (from SOURCE.md), expected kind (null = success).
    public static TheoryData<string, int, UsbipdErrorKind?> Fixtures() => new()
    {
        { "no-device-busid.txt", 1, UsbipdErrorKind.DeviceNotFound },
        { "attach-not-shared.txt", 1, UsbipdErrorKind.DeviceNotShared },
        { "attach-already-attached.txt", 1, UsbipdErrorKind.DeviceAlreadyAttached },
        { "attach-service-not-running.txt", 1, UsbipdErrorKind.ServiceNotRunning },
        { "attach-wsl-not-available.txt", 1, UsbipdErrorKind.WslNotAvailable },
        { "attach-no-distributions.txt", 1, UsbipdErrorKind.NoWslDistribution },
        { "attach-no-wsl2-distribution.txt", 1, UsbipdErrorKind.NoWsl2Distribution },
        { "attach-no-wsl2-running.txt", 1, UsbipdErrorKind.WslNotRunning },
        { "attach-kernel-not-capable.txt", 1, UsbipdErrorKind.WslKernelNotCapable },
        { "attach-firewall.txt", 1, UsbipdErrorKind.FirewallBlocked },
        { "attach-device-busy.txt", 1, UsbipdErrorKind.DeviceBusy },
        { "attach-success.txt", 0, null },
        { "access-denied.txt", 3, UsbipdErrorKind.AccessDenied },
        { "bind-already-shared.txt", 0, null },
        { "unbind-already-not-shared.txt", 0, null },
        { "detach-already-not-attached.txt", 0, null },
        { "hardware-id-not-found.txt", 1, UsbipdErrorKind.DeviceNotFound },
        { "hardware-id-multiple.txt", 1, UsbipdErrorKind.MultipleDevicesFound },
        { "canceled.txt", 4, UsbipdErrorKind.Canceled },
        { "parse-error-busid.txt", 2, UsbipdErrorKind.InvalidArguments },
        { "parse-error-wsl-required.txt", 2, UsbipdErrorKind.InvalidArguments },
    };

    [Fact]
    public void Every_error_fixture_is_covered()
    {
        var files = Directory.GetFiles(Fixture.Path("errors"), "*.txt").Select(Path.GetFileName);

        files.Should().BeEquivalentTo(Fixtures().Select(row => row.Data.Item1));
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Fixture_maps_to_typed_error(string file, int exitCode, UsbipdErrorKind? expected)
    {
        var error = UsbipdErrorParser.Parse(exitCode, Fixture.Read("errors/" + file));

        (error?.Kind).Should().Be(expected);
    }

    [Theory]
    [MemberData(nameof(Fixtures))]
    public void Fixture_maps_identically_with_lf_and_bom(string file, int exitCode, UsbipdErrorKind? expected)
    {
        var text = Fixture.Read("errors/" + file);

        (UsbipdErrorParser.Parse(exitCode, Fixture.WithLf(text))?.Kind).Should().Be(expected);
        (UsbipdErrorParser.Parse(exitCode, Fixture.WithBom(text))?.Kind).Should().Be(expected);
    }

    [Theory]
    [InlineData("usbipd")]
    [InlineData("usbipd.exe")]
    [InlineData("Usbipd")]
    public void Any_program_name_prefix_is_accepted(string prefix)
    {
        var error = UsbipdErrorParser.Parse(1, $"{prefix}: error: There is no device with busid '9-9'.\r\n");

        error!.Kind.Should().Be(UsbipdErrorKind.DeviceNotFound);
        error.Message.Should().Be("There is no device with busid '9-9'.");
    }

    [Fact]
    public void Messages_keep_level_and_order()
    {
        var messages = UsbipdErrorParser.ParseMessages(Fixture.Read("errors/attach-firewall.txt"));

        messages.Select(m => m.Level).Should().Equal(
            UsbipdMessageLevel.Info, UsbipdMessageLevel.Info, UsbipdMessageLevel.Info,
            UsbipdMessageLevel.Warning, UsbipdMessageLevel.Error);
        messages[^1].Text.Should().Be("Failed to attach device with busid '1-3'.");
    }

    [Fact]
    public void Error_carries_last_error_line_raw_output_and_messages()
    {
        var raw = Fixture.Read("errors/attach-device-busy.txt");

        var error = UsbipdErrorParser.Parse(1, raw)!;

        error.Message.Should().Be("Failed to attach device with busid '1-3'.");
        error.ExitCode.Should().Be(1);
        error.RawOutput.Should().Be(raw);
        error.Messages.Should().HaveCount(5);
    }

    [Fact]
    public void Plain_attach_failure_without_known_warning_is_attach_failed()
    {
        UsbipdErrorParser.Parse(1, "usbipd: error: Failed to attach device with busid '1-3'.")!
            .Kind.Should().Be(UsbipdErrorKind.AttachFailed);
    }

    [Theory]
    [InlineData("usbipd: error: The VBoxUsbMon driver is currently not running; a reboot should fix that.", UsbipdErrorKind.DriverProblem)]
    [InlineData("usbipd: error: VBoxUsbMon version 6.1 is not supported; a repair or re-install of this software may fix that.", UsbipdErrorKind.DriverProblem)]
    [InlineData("usbipd: error: WSL support was not installed; reinstall this application with the WSL feature enabled.", UsbipdErrorKind.WslSupportNotInstalled)]
    [InlineData("usbipd: error: The selected WSL distribution is not running. Keep a command prompt to the distribution open to leave it running.", UsbipdErrorKind.WslNotRunning)]
    [InlineData("usbipd: error: Loading vhci_hcd failed; update with 'wsl --update'.", UsbipdErrorKind.WslKernelNotCapable)]
    [InlineData("usbipd: error: Unable to determine host address.", UsbipdErrorKind.WslSetupFailed)]
    [InlineData("usbipd: error: Failed to detach device with busid '1-4'.", UsbipdErrorKind.DetachFailed)]
    [InlineData("usbipd: error: There is no device with guid '00000000-0000-4000-8000-000000000009'.", UsbipdErrorKind.DeviceNotFound)]
    [InlineData("usbipd: error: Manipulating the USBIP stub devices is not supported; use the original device VID:PID.", UsbipdErrorKind.StubDevice)]
    public void Catalogue_messages_map_to_kinds(string stderr, UsbipdErrorKind expected)
    {
        UsbipdErrorParser.Parse(1, stderr)!.Kind.Should().Be(expected);
    }

    [Fact]
    public void Unknown_error_keeps_raw_text()
    {
        var error = UsbipdErrorParser.Parse(1, "usbipd: error: Something completely new happened.")!;

        error.Kind.Should().Be(UsbipdErrorKind.Unknown);
        error.Message.Should().Be("Something completely new happened.");
    }

    [Fact]
    public void Crash_without_usbipd_prefix_uses_first_line_as_message()
    {
        var error = UsbipdErrorParser.Parse(-532462766, "Unhandled exception. System.Exception: boom\r\n   at Foo()")!;

        error.Kind.Should().Be(UsbipdErrorKind.Unknown);
        error.Message.Should().Be("Unhandled exception. System.Exception: boom");
    }

    [Fact]
    public void Failure_without_output_has_generic_message()
    {
        UsbipdErrorParser.Parse(1, "")!.Message.Should().Be("usbipd exited with code 1.");
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(1, UsbipdErrorKind.Unknown)]
    [InlineData(2, UsbipdErrorKind.InvalidArguments)]
    [InlineData(3, UsbipdErrorKind.AccessDenied)]
    [InlineData(4, UsbipdErrorKind.Canceled)]
    [InlineData(42, UsbipdErrorKind.Unknown)]
    public void Exit_code_only_mapping(int exitCode, UsbipdErrorKind? expected)
    {
        (UsbipdErrorParser.FromExitCode(exitCode)?.Kind).Should().Be(expected);
    }
}
