using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Threading;
using Xunit;

namespace Portlotse.Core.Tests.Threading;

public class RefreshLoopTests
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(5);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Counts refreshes and advances the fake clock in small steps, giving the loop time to react.</summary>
    private sealed class Harness : IDisposable
    {
        private int _count;

        public Harness()
        {
            Loop = new RefreshLoop(
                _ =>
                {
                    Interlocked.Increment(ref _count);
                    return Task.CompletedTask;
                },
                Time)
            { Interval = Interval };
        }

        public FakeTimeProvider Time { get; } = new();

        public RefreshLoop Loop { get; }

        public int Count => Volatile.Read(ref _count);

        public async Task StartAsync()
        {
            Loop.Start();
            await AdvanceAsync(TimeSpan.Zero);
            Count.Should().Be(1);
        }

        public async Task AdvanceAsync(TimeSpan time)
        {
            var step = TimeSpan.FromMilliseconds(100);
            await Task.Delay(30, Ct);
            for (var passed = TimeSpan.Zero; passed < time; passed += step)
            {
                Time.Advance(step);
                await Task.Delay(10, Ct);
            }

            await Task.Delay(30, Ct);
        }

        public void Dispose() => Loop.Dispose();
    }

    [Fact]
    public async Task Refreshes_at_start_and_periodically()
    {
        using var harness = new Harness();
        harness.Count.Should().Be(0);
        await harness.StartAsync();

        await harness.AdvanceAsync(TimeSpan.FromSeconds(4));
        harness.Count.Should().Be(1);
        await harness.AdvanceAsync(TimeSpan.FromSeconds(2));
        harness.Count.Should().Be(2);
    }

    [Fact]
    public async Task A_burst_of_requests_leads_to_one_refresh_after_it_settled()
    {
        using var harness = new Harness();
        await harness.StartAsync();

        for (var i = 0; i < 4; i++)
        {
            harness.Loop.Request();
            harness.Loop.Request();
            await harness.AdvanceAsync(TimeSpan.FromMilliseconds(200));
        }

        harness.Count.Should().Be(1);
        await harness.AdvanceAsync(TimeSpan.FromMilliseconds(600));
        harness.Count.Should().Be(2);
        await harness.AdvanceAsync(TimeSpan.FromSeconds(3));
        harness.Count.Should().Be(2);
    }

    [Fact]
    public async Task Endless_requests_do_not_postpone_the_refresh_forever()
    {
        using var harness = new Harness();
        await harness.StartAsync();

        for (var i = 0; i < 15; i++)
        {
            harness.Loop.Request();
            await harness.AdvanceAsync(TimeSpan.FromMilliseconds(200));
        }

        harness.Count.Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task Paused_loop_only_serves_requests_and_catches_up_on_resume()
    {
        using var harness = new Harness();
        await harness.StartAsync();
        harness.Loop.IsPaused = true;

        await harness.AdvanceAsync(TimeSpan.FromSeconds(11));
        harness.Count.Should().Be(1);

        harness.Loop.Request();
        await harness.AdvanceAsync(TimeSpan.FromSeconds(1));
        harness.Count.Should().Be(2);

        harness.Loop.IsPaused = false;
        await harness.AdvanceAsync(TimeSpan.FromSeconds(1));
        harness.Count.Should().Be(3);
    }

    [Fact]
    public async Task Stops_when_disposed()
    {
        var harness = new Harness();
        await harness.StartAsync();

        harness.Dispose();
        harness.Dispose();
        harness.Loop.Request();
        harness.Loop.Start();
        await harness.AdvanceAsync(TimeSpan.FromSeconds(6));

        harness.Count.Should().Be(1);
    }

    [Fact]
    public async Task Changing_the_interval_applies_right_away()
    {
        using var harness = new Harness();
        await harness.StartAsync();

        harness.Loop.Interval = TimeSpan.FromSeconds(1);
        await harness.AdvanceAsync(TimeSpan.FromSeconds(1));
        harness.Count.Should().Be(2, "the change requests a refresh");

        await harness.AdvanceAsync(TimeSpan.FromSeconds(1.5));
        harness.Count.Should().BeGreaterThan(2);
    }
}
