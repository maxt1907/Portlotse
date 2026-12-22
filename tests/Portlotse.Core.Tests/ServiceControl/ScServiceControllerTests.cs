using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.ServiceControl;
using Portlotse.Core.Tests.TestSupport;
using Xunit;

namespace Portlotse.Core.Tests.ServiceControl;

public class ScServiceControllerTests
{
    private const string Sc = @"C:\Windows\System32\sc.exe";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly FakeSystemEnvironment Env =
        new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows").WithFile(Sc);

    private static ScServiceController Controller(IServiceStatusSource status, IElevatedRunner elevated) =>
        new(status, elevated, Env) { PollInterval = TimeSpan.FromMilliseconds(1), StartTimeout = TimeSpan.FromSeconds(2) };

    [Fact]
    public async Task Start_runs_sc_elevated_and_waits_until_running()
    {
        var states = new Queue<ServiceState>([ServiceState.Stopped, ServiceState.StartPending, ServiceState.StartPending, ServiceState.Running]);
        var status = new FakeServiceStatusSource(_ => states.Count > 1 ? states.Dequeue() : states.Peek());
        var elevated = new FakeElevatedRunner(_ => new ElevatedProcessResult(0));

        var result = await Controller(status, elevated).StartAsync("usbipd", Ct);

        result.Should().Be(new ServiceStartResult(ServiceStartOutcome.Started, 0));
        elevated.Calls.Single().Should().BeEquivalentTo(new ProcessCall(Sc, ["start", "usbipd"], TimeSpan.FromSeconds(15)));
        status.Calls.Should().HaveCount(4);
    }

    [Fact]
    public async Task Start_of_running_service_does_nothing()
    {
        var elevated = new FakeElevatedRunner(_ => throw new InvalidOperationException("not expected"));

        var result = await Controller(new FakeServiceStatusSource(ServiceState.Running), elevated).StartAsync("usbipd", Ct);

        result.Succeeded.Should().BeTrue();
        elevated.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Start_of_missing_service_reports_not_installed()
    {
        var elevated = new FakeElevatedRunner(_ => throw new InvalidOperationException("not expected"));

        var result = await Controller(new FakeServiceStatusSource(ServiceState.NotInstalled), elevated).StartAsync("usbipd", Ct);

        result.Outcome.Should().Be(ServiceStartOutcome.NotInstalled);
    }

    [Fact]
    public async Task Declined_prompt_is_reported()
    {
        var result = await Controller(
            new FakeServiceStatusSource(ServiceState.Stopped),
            new FakeElevatedRunner(_ => ElevatedProcessResult.UserDeclined)).StartAsync("usbipd", Ct);

        result.Outcome.Should().Be(ServiceStartOutcome.Declined);
    }

    [Fact]
    public async Task Sc_failure_is_reported_with_exit_code()
    {
        var result = await Controller(
            new FakeServiceStatusSource(ServiceState.Stopped),
            new FakeElevatedRunner(_ => new ElevatedProcessResult(1058))).StartAsync("usbipd", Ct);

        result.Should().Be(new ServiceStartResult(ServiceStartOutcome.Failed, 1058));
    }

    [Fact]
    public async Task Already_running_exit_code_counts_as_success()
    {
        var states = new Queue<ServiceState>([ServiceState.Stopped, ServiceState.Running]);
        var result = await Controller(
            new FakeServiceStatusSource(_ => states.Count > 1 ? states.Dequeue() : states.Peek()),
            new FakeElevatedRunner(_ => new ElevatedProcessResult(ScServiceController.ErrorServiceAlreadyRunning))).StartAsync("usbipd", Ct);

        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task Service_that_never_runs_times_out()
    {
        var result = await Controller(
            new FakeServiceStatusSource(ServiceState.Stopped),
            new FakeElevatedRunner(_ => new ElevatedProcessResult(0))).StartAsync("usbipd", Ct);

        result.Outcome.Should().Be(ServiceStartOutcome.TimedOut);
    }

    [Fact]
    public async Task Elevated_timeout_is_reported()
    {
        var result = await Controller(
            new FakeServiceStatusSource(ServiceState.Stopped),
            new FakeElevatedRunner(_ => new ElevatedProcessResult(-1, TimedOut: true))).StartAsync("usbipd", Ct);

        result.Outcome.Should().Be(ServiceStartOutcome.TimedOut);
    }

    [Fact]
    public async Task Sc_that_cannot_start_is_a_failure()
    {
        var result = await Controller(
            new FakeServiceStatusSource(ServiceState.Stopped),
            new FakeElevatedRunner(_ => throw new ProcessStartException("x"))).StartAsync("usbipd", Ct);

        result.Outcome.Should().Be(ServiceStartOutcome.Failed);
    }
}
