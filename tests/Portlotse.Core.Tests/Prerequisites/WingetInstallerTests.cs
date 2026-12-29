using FluentAssertions;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.Prerequisites;

public class WingetInstallerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly FakeVisibleProcessRunner NoWindow = new(_ => throw new InvalidOperationException("not expected"));

    [Fact]
    public async Task Is_available_when_version_succeeds()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok("v1.12.0"));

        (await new WingetInstaller(runner, NoWindow).IsAvailableAsync(Ct)).Should().BeTrue();
        runner.Calls.Single().Should().BeEquivalentTo(new ProcessCall("winget.exe", ["--version"], TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Is_unavailable_when_it_cannot_start()
    {
        var runner = new FakeProcessRunner(_ => throw new ProcessStartException("not found"));

        (await new WingetInstaller(runner, NoWindow).IsAvailableAsync(Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task Is_unavailable_on_failure_or_timeout()
    {
        (await new WingetInstaller(new FakeProcessRunner(_ => FakeProcessRunner.Fail(1, "x")), NoWindow).IsAvailableAsync(Ct)).Should().BeFalse();
        (await new WingetInstaller(new FakeProcessRunner(_ => new ProcessResult(-1, "", "", true)), NoWindow).IsAvailableAsync(Ct)).Should().BeFalse();
    }

    [Theory]
    [InlineData(false, "install")]
    [InlineData(true, "upgrade")]
    public async Task Install_runs_winget_in_a_visible_window(bool upgrade, string command)
    {
        var window = new FakeVisibleProcessRunner(_ => new VisibleProcessResult(0));

        var result = await new WingetInstaller(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), window).InstallUsbipdAsync(upgrade, Ct);

        result.Succeeded.Should().BeTrue();
        window.Calls.Single().Should().BeEquivalentTo(
            new ProcessCall("winget.exe", [command, "--exact", "--id", "dorssel.usbipd-win"], TimeSpan.FromMinutes(30)));
    }

    [Fact]
    public async Task Install_reports_failure_exit_code()
    {
        var window = new FakeVisibleProcessRunner(_ => new VisibleProcessResult(unchecked((int)0x8A150014)));

        var result = await new WingetInstaller(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), window).InstallUsbipdAsync(false, Ct);

        result.Succeeded.Should().BeFalse();
        result.ExitCode.Should().Be(unchecked((int)0x8A150014));
    }

    [Fact]
    public async Task Install_reports_start_failure()
    {
        var window = new FakeVisibleProcessRunner(_ => throw new ProcessStartException("nope"));

        var result = await new WingetInstaller(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), window).InstallUsbipdAsync(false, Ct);

        result.Should().Be(new WingetResult(-1, StartFailed: true));
    }
}
