using FluentAssertions;
using Portlotse.Core.Prerequisites;
using Portlotse.Core.Processes;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.Prerequisites;

public class PrerequisiteCheckerTests
{
    private const string Usbipd = @"C:\Program Files\usbipd-win\usbipd.exe";

    private static readonly WslStatus WslRunning = new(true, ["Ubuntu"], ["Ubuntu"]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static FakeSystemEnvironment Installed() =>
        new FakeSystemEnvironment().Set("ProgramW6432", @"C:\Program Files").WithFile(Usbipd);

    private static FakeProcessRunner VersionRunner(string output) =>
        new(_ => FakeProcessRunner.Ok(output));

    private static PrerequisiteChecker Checker(
        FakeSystemEnvironment env,
        IProcessRunner? runner = null,
        ServiceState service = ServiceState.Running,
        WslStatus? wsl = null,
        FakeWingetInstaller? winget = null) =>
        new(
            new UsbipdLocator(env),
            runner ?? VersionRunner(Fixture.Read("real/version.txt")),
            new FakeServiceStatusSource(service),
            new FakeWslStatusService(wsl ?? WslRunning),
            winget ?? new FakeWingetInstaller(available: true));

    [Fact]
    public async Task All_present_is_ok()
    {
        var winget = new FakeWingetInstaller(available: true);
        var runner = VersionRunner(Fixture.Read("real/version.txt"));

        var report = await Checker(Installed(), runner, winget: winget).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.Ok);
        report.IsOk.Should().BeTrue();
        report.UsbipdPath.Should().Be(Usbipd);
        report.UsbipdVersion.Should().Be(new Version(5, 3, 0));
        report.ServiceState.Should().Be(ServiceState.Running);
        report.Wsl.Should().Be(WslRunning);
        report.WingetAvailable.Should().BeFalse("winget is only probed when it is needed");
        winget.AvailabilityChecks.Should().Be(0);
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ProcessCall(Usbipd, ["--version"], TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task Missing_executable_is_UsbipdMissing_and_probes_winget()
    {
        var runner = VersionRunner("unused");

        var report = await Checker(new FakeSystemEnvironment(), runner, ServiceState.NotInstalled).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdMissing);
        report.UsbipdPath.Should().BeNull();
        report.WingetAvailable.Should().BeTrue();
        runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Missing_service_is_UsbipdMissing()
    {
        var report = await Checker(Installed(), service: ServiceState.NotInstalled).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdMissing);
    }

    [Fact]
    public async Task Executable_that_cannot_start_is_UsbipdOutdated()
    {
        var runner = new FakeProcessRunner(_ => throw new ProcessStartException("broken"));

        var report = await Checker(Installed(), runner).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdOutdated);
        report.UsbipdVersion.Should().BeNull();
    }

    [Theory]
    [InlineData("4.4.0")]
    [InlineData("4.99.1+Branch.master")]
    public async Task Old_version_is_UsbipdOutdated(string output)
    {
        var report = await Checker(Installed(), VersionRunner(output), winget: new FakeWingetInstaller(false)).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdOutdated);
        report.WingetAvailable.Should().BeFalse();
    }

    [Theory]
    [InlineData("5.0.0")]
    [InlineData("5.0")]
    [InlineData("6.1.2-beta+meta")]
    public async Task Minimum_version_or_newer_is_accepted(string output)
    {
        var report = await Checker(Installed(), VersionRunner(output)).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.Ok);
    }

    [Fact]
    public async Task Unreadable_version_is_UsbipdOutdated()
    {
        var report = await Checker(Installed(), VersionRunner("garbage")).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdOutdated);
    }

    [Fact]
    public async Task Version_timeout_is_UsbipdOutdated()
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(-1, "5.3.0", string.Empty, TimedOut: true));

        var report = await Checker(Installed(), runner).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdOutdated);
    }

    [Theory]
    [InlineData(ServiceState.Stopped)]
    [InlineData(ServiceState.StartPending)]
    [InlineData(ServiceState.Paused)]
    public async Task Service_not_running_is_ServiceStopped(ServiceState state)
    {
        var report = await Checker(Installed(), service: state).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.ServiceStopped);
        report.ServiceState.Should().Be(state);
    }

    [Fact]
    public async Task Failing_service_query_is_tolerated_as_unknown()
    {
        var checker = new PrerequisiteChecker(
            new UsbipdLocator(Installed()),
            VersionRunner("5.3.0"),
            new FakeServiceStatusSource(_ => throw new InvalidOperationException("no access")),
            new FakeWslStatusService(WslRunning),
            new FakeWingetInstaller(true));

        var report = await checker.CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.Ok);
        report.ServiceState.Should().Be(ServiceState.Unknown);
    }

    [Fact]
    public async Task Missing_wsl_is_WslMissing()
    {
        var report = await Checker(Installed(), wsl: WslStatus.NotInstalled).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.WslMissing);
    }

    [Fact]
    public async Task Wsl_without_running_distribution_is_ok()
    {
        var report = await Checker(Installed(), wsl: new WslStatus(true, ["Ubuntu"], [])).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.Ok);
        report.Wsl!.IsDistributionRunning.Should().BeFalse();
    }

    [Fact]
    public async Task Wsl_without_installed_distribution_is_ok()
    {
        var report = await Checker(Installed(), wsl: new WslStatus(true, [], [])).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.Ok);
        report.Wsl!.IsDistributionInstalled.Should().BeFalse();
    }

    [Fact]
    public async Task Problems_are_reported_in_priority_order()
    {
        var report = await Checker(Installed(), VersionRunner("4.0.0"), ServiceState.Stopped, WslStatus.NotInstalled).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.UsbipdOutdated);
    }

    [Fact]
    public async Task Service_stopped_wins_over_missing_wsl()
    {
        var report = await Checker(Installed(), service: ServiceState.Stopped, wsl: WslStatus.NotInstalled).CheckAsync(Ct);

        report.Status.Should().Be(PrerequisiteStatus.ServiceStopped);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        var runner = new FakeProcessRunner((_, ct) => Task.FromCanceled<ProcessResult>(new CancellationToken(canceled: true)));
        await cts.CancelAsync();

        var act = () => Checker(Installed(), runner).CheckAsync(cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }
}
