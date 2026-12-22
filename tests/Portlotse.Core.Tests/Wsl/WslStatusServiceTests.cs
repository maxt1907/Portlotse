using System.Text;
using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.Wsl;

public class WslStatusServiceTests
{
    private const string Wsl = @"C:\Windows\System32\wsl.exe";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly FakeSystemEnvironment Env =
        new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows").WithFile(Wsl);

    private static FakeProcessRunner Runner(ProcessResult status, ProcessResult? installed = null, ProcessResult? running = null, ProcessResult? verbose = null) =>
        new(call => call.Arguments switch
        {
            ["--status"] => status,
            ["--list", "--quiet"] => installed ?? FakeProcessRunner.Ok(),
            ["--list", "--running", "--quiet"] => running ?? FakeProcessRunner.Ok(),
            ["--list", "--running", "--verbose"] => verbose ?? FakeProcessRunner.Fail(-1, string.Empty),
            _ => throw new InvalidOperationException("unexpected arguments"),
        });

    [Fact]
    public async Task Installed_with_running_distributions()
    {
        var runner = Runner(
            FakeProcessRunner.Ok("ignored"),
            FakeProcessRunner.Ok("Ubuntu\r\nDebian\r\n"),
            FakeProcessRunner.Ok("Ubuntu\r\n"));

        var status = await new WslStatusService(runner, Env).GetStatusAsync(Ct);

        status.Should().BeEquivalentTo(new WslStatus(true, ["Ubuntu", "Debian"], ["Ubuntu"]));
        status.IsDistributionInstalled.Should().BeTrue();
        status.IsDistributionRunning.Should().BeTrue();
        runner.Calls.Select(c => string.Join(' ', c.Arguments)).Should().Equal("--status", "--list --quiet", "--list --running --quiet", "--list --running --verbose");
        runner.Calls.Should().AllSatisfy(c =>
        {
            c.FileName.Should().Be(Wsl);
            c.OutputEncoding.Should().Be(Encoding.Unicode, "wsl.exe writes UTF-16LE");
            c.Timeout.Should().Be(TimeSpan.FromSeconds(15));
        });
    }

    [Fact]
    public async Task Running_wsl_1_distributions_are_left_out()
    {
        // Format from microsoft/WSL, src/windows/common/WslClient.cpp (ListDistributionsHelper).
        const string verbose =
            "  NAME              STATE           VERSION\r\n" +
            "* FedoraLinux-45    Running         2\r\n" +
            "  Legacy            Running         1\r\n" +
            "  Debian            Running         2\r\n";
        var runner = Runner(
            FakeProcessRunner.Ok(),
            FakeProcessRunner.Ok("FedoraLinux-45\r\nLegacy\r\nDebian\r\n"),
            FakeProcessRunner.Ok("FedoraLinux-45\r\nLegacy\r\nDebian\r\n"),
            FakeProcessRunner.Ok(verbose));

        var status = await new WslStatusService(runner, Env).GetStatusAsync(Ct);

        status.RunningDistributions.Should().Equal("FedoraLinux-45", "Debian");
        status.InstalledDistributions.Should().HaveCount(3);
    }

    [Theory]
    [InlineData("")]
    [InlineData("\r\n")]
    [InlineData("\uFEFF")]
    public async Task Empty_lists_mean_no_distribution(string output)
    {
        var runner = Runner(FakeProcessRunner.Ok(), FakeProcessRunner.Ok(output), FakeProcessRunner.Ok(output));

        var status = await new WslStatusService(runner, Env).GetStatusAsync(Ct);

        status.IsInstalled.Should().BeTrue();
        status.IsDistributionInstalled.Should().BeFalse();
        status.IsDistributionRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Failing_list_output_is_not_parsed()
    {
        var failed = new ProcessResult(-1, "Some error message", string.Empty, TimedOut: false);

        var status = await new WslStatusService(Runner(FakeProcessRunner.Ok(), failed, failed), Env).GetStatusAsync(Ct);

        status.Should().BeEquivalentTo(new WslStatus(true, [], []));
    }

    [Fact]
    public async Task Failing_status_means_not_installed()
    {
        var runner = Runner(FakeProcessRunner.Fail(-1, string.Empty));

        var status = await new WslStatusService(runner, Env).GetStatusAsync(Ct);

        status.Should().Be(WslStatus.NotInstalled);
        runner.Calls.Should().ContainSingle();
    }

    [Fact]
    public async Task Timed_out_status_means_not_installed()
    {
        var runner = Runner(new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true));

        (await new WslStatusService(runner, Env).GetStatusAsync(Ct)).IsInstalled.Should().BeFalse();
    }

    [Fact]
    public async Task Missing_wsl_exe_means_not_installed()
    {
        var environment = new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows");
        var runner = Runner(FakeProcessRunner.Ok());

        (await new WslStatusService(runner, environment).GetStatusAsync(Ct)).Should().Be(WslStatus.NotInstalled);
        runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Unstartable_wsl_exe_means_not_installed()
    {
        var runner = new FakeProcessRunner(_ => throw new ProcessStartException("access denied"));

        (await new WslStatusService(runner, Env).GetStatusAsync(Ct)).Should().Be(WslStatus.NotInstalled);
    }

    [Theory]
    [InlineData("", new string[0])]
    [InlineData("Ubuntu\n", new[] { "Ubuntu" })]
    [InlineData("\uFEFFUbuntu-24.04\r\n\r\n  Debian  \r\n", new[] { "Ubuntu-24.04", "Debian" })]
    [InlineData("U\0b\0u\0n\0t\0u\0\r\0\n\0", new[] { "Ubuntu" })]
    [InlineData("Ubuntu\nubuntu\n", new[] { "Ubuntu" })]
    public void ParseDistributionList(string output, string[] expected) =>
        WslStatusService.ParseDistributionList(output).Should().Equal(expected);
}
