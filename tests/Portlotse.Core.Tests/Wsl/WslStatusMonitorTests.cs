using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.Wsl;

public class WslStatusMonitorTests
{
    private sealed class Service : IWslStatusService
    {
        public string[] Running { get; set; } = [];

        public Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken) =>
            Task.FromResult(new WslStatus(true, ["Ubuntu"], Running.ToArray()));
    }

    [Fact]
    public async Task Reports_a_started_distribution_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FakeTimeProvider();
        var service = new Service();
        using var monitor = new WslStatusMonitor(service, time);
        var raised = 0;
        monitor.StatusChanged += (_, _) => Interlocked.Increment(ref raised);
        monitor.Status.Should().BeNull();

        monitor.Start();
        await Task.Delay(100, ct);
        monitor.Status!.IsDistributionRunning.Should().BeFalse();

        for (var i = 0; i < 3; i++)
        {
            time.Advance(WslStatusMonitor.PollInterval);
            await Task.Delay(100, ct);
        }

        raised.Should().Be(1);

        service.Running = ["Ubuntu"];
        time.Advance(WslStatusMonitor.PollInterval);
        await Task.Delay(100, ct);

        monitor.Status!.RunningDistributions.Should().Equal("Ubuntu");
        raised.Should().Be(2);
    }
}
