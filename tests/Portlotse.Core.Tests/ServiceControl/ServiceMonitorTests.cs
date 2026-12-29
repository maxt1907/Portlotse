using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.ServiceControl;
using Xunit;

namespace Portlotse.Core.Tests.ServiceControl;

public class ServiceMonitorTests
{
    private sealed class Services : IServiceController
    {
        public ServiceState State { get; set; } = ServiceState.Running;

        public Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken) => Task.FromResult(State);

        public Task<ServiceStartResult> StartAsync(string serviceName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    [Fact]
    public async Task Reports_stop_and_start_but_no_transitions()
    {
        var ct = TestContext.Current.CancellationToken;
        var time = new FakeTimeProvider();
        var services = new Services();
        using var monitor = new ServiceMonitor(services, time);
        var reported = new List<bool?>();
        monitor.IsRunningChanged += (_, _) => reported.Add(monitor.IsRunning);
        monitor.IsRunning.Should().BeNull();
        monitor.Start();
        await Task.Delay(100, ct);

        foreach (var state in new[]
        {
            ServiceState.Running, ServiceState.StopPending, ServiceState.Stopped, ServiceState.Unknown,
            ServiceState.StartPending, ServiceState.Running,
        })
        {
            services.State = state;
            time.Advance(ServiceMonitor.PollInterval);
            await Task.Delay(100, ct);
        }

        reported.Should().Equal(true, false, true);
    }
}
