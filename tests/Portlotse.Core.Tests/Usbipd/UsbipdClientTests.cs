using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class UsbipdClientTests
{
    private const string Exe = @"C:\Program Files\usbipd-win\usbipd.exe";

    private static readonly UsbipdClientOptions Options = new()
    {
        ExecutablePath = Exe,
        DetachPollInterval = TimeSpan.FromMilliseconds(1),
        DetachSettleTimeout = TimeSpan.FromSeconds(2),
    };

    private static readonly FakeElevatedRunner NoElevation =
        new(_ => throw new InvalidOperationException("elevation not expected"));

    private static UsbipdClient Client(IProcessRunner runner, IElevatedRunner? elevated = null) =>
        new(runner, elevated ?? NoElevation, Options);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetState_runs_usbipd_state_with_10s_timeout_and_parses_devices()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok(Fixture.Read("state-mixed.json")));

        var devices = await Client(runner).GetStateAsync(Ct);

        devices.Should().HaveCount(6);
        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ProcessCall(Exe, ["state"], TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public async Task GetVersion_parses_fixture()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok(Fixture.Read("real/version.txt")));

        (await Client(runner).GetVersionAsync(Ct)).Should().Be(new Version(5, 3, 0));
        runner.Calls.Single().Arguments.Should().Equal("--version");
    }

    [Fact]
    public async Task GetVersion_with_garbage_throws_invalid_output()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok("unexpected"));

        var act = () => Client(runner).GetVersionAsync(Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.InvalidOutput);
    }

    [Fact]
    public async Task Attach_passes_busid_and_wsl_as_separate_arguments_with_30s_timeout()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Ok(stdErr: Fixture.Read("errors/attach-success.txt")));

        await Client(runner).AttachAsync("1-3", Ct);

        runner.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ProcessCall(Exe, ["attach", "--busid", "1-3", "--wsl"], TimeSpan.FromSeconds(30)));
    }

    [Theory]
    [InlineData("attach-not-shared.txt", UsbipdErrorKind.DeviceNotShared)]
    [InlineData("attach-no-wsl2-running.txt", UsbipdErrorKind.WslNotRunning)]
    [InlineData("attach-firewall.txt", UsbipdErrorKind.FirewallBlocked)]
    public async Task Attach_failure_throws_typed_error(string fixture, UsbipdErrorKind expected)
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Fail(1, Fixture.Read("errors/" + fixture)));

        var act = () => Client(runner).AttachAsync("1-3", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(expected);
    }

    [Theory]
    [InlineData("IncompatibleHub")]
    [InlineData("1-3 --force")]
    [InlineData("")]
    public async Task Invalid_bus_ids_are_rejected_before_invoking_usbipd(string busId)
    {
        var runner = new FakeProcessRunner(_ => throw new InvalidOperationException("must not run"));
        var client = Client(runner);

        await FluentActions.Awaiting(() => client.AttachAsync(busId, Ct)).Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => client.DetachAsync(busId, Ct)).Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => client.BindAsync(busId, false, Ct)).Should().ThrowAsync<ArgumentException>();
        await FluentActions.Awaiting(() => client.UnbindAsync(busId, Ct)).Should().ThrowAsync<ArgumentException>();
        runner.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Timeout_throws_timeout_error()
    {
        var runner = new FakeProcessRunner(_ => new ProcessResult(-1, "", "", TimedOut: true));

        var act = () => Client(runner).AttachAsync("1-3", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.Timeout);
    }

    [Fact]
    public async Task Missing_executable_throws_executable_not_found()
    {
        var runner = new FakeProcessRunner(_ => throw new ProcessStartException("not found") { FileName = Exe });

        var act = () => Client(runner).GetStateAsync(Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.ExecutableNotFound);
    }

    [Fact]
    public async Task Cancellation_propagates_as_operation_canceled()
    {
        var runner = new FakeProcessRunner(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return FakeProcessRunner.Ok();
        });
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var act = () => Client(runner).AttachAsync("1-3", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Detach_waits_until_state_no_longer_reports_attached()
    {
        var attached = Fixture.Read("state-mixed.json");
        var detached = attached.Replace("\"172.20.0.2\"", "null", StringComparison.Ordinal);
        var stateReads = 0;
        var runner = new FakeProcessRunner(call => call.Arguments[0] switch
        {
            "detach" => FakeProcessRunner.Ok(),
            "state" => FakeProcessRunner.Ok(++stateReads < 3 ? attached : detached),
            _ => throw new InvalidOperationException(),
        });

        await Client(runner).DetachAsync("1-4", Ct);

        runner.Calls.Select(c => c.Arguments[0]).Should().Equal("detach", "state", "state", "state");
        runner.Calls.First().Should().BeEquivalentTo(new ProcessCall(Exe, ["detach", "--busid", "1-4"], TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task Detach_gives_up_waiting_after_settle_timeout_without_failing()
    {
        var attached = Fixture.Read("state-mixed.json");
        var runner = new FakeProcessRunner(call => call.Arguments[0] == "detach" ? FakeProcessRunner.Ok() : FakeProcessRunner.Ok(attached));
        var options = new UsbipdClientOptions
        {
            ExecutablePath = Exe,
            DetachPollInterval = TimeSpan.FromMilliseconds(5),
            DetachSettleTimeout = TimeSpan.FromMilliseconds(50),
        };
        using var client = new UsbipdClient(runner, NoElevation, options);

        await client.DetachAsync("1-4", Ct);

        runner.Calls.Count(c => c.Arguments[0] == "state").Should().BeGreaterThan(1);
    }

    [Fact]
    public async Task Detach_failure_throws_without_polling()
    {
        var runner = new FakeProcessRunner(_ => FakeProcessRunner.Fail(1, "usbipd: error: Failed to detach device with busid '1-4'."));

        var act = () => Client(runner).DetachAsync("1-4", Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.DetachFailed);
        runner.Calls.Should().ContainSingle();
    }

    [Theory]
    [InlineData(false, new[] { "bind", "--busid", "1-2" })]
    [InlineData(true, new[] { "bind", "--busid", "1-2", "--force" })]
    public async Task Bind_runs_elevated_with_15s_timeout(bool force, string[] expectedArgs)
    {
        var elevated = new FakeElevatedRunner(_ => new ElevatedProcessResult(0));
        var runner = new FakeProcessRunner(_ => throw new InvalidOperationException("bind must not run unelevated"));

        await Client(runner, elevated).BindAsync("1-2", force, Ct);

        elevated.Calls.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new ProcessCall(Exe, expectedArgs, TimeSpan.FromSeconds(15)));
    }

    [Fact]
    public async Task Unbind_runs_elevated()
    {
        var elevated = new FakeElevatedRunner(_ => new ElevatedProcessResult(0));

        await Client(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), elevated).UnbindAsync("1-3", Ct);

        elevated.Calls.Single().Arguments.Should().Equal("unbind", "--busid", "1-3");
    }

    public static TheoryData<ElevatedProcessResult, UsbipdErrorKind> ElevatedFailures() => new()
    {
        { ElevatedProcessResult.UserDeclined, UsbipdErrorKind.ElevationDeclined },
        { new ElevatedProcessResult(-1, TimedOut: true), UsbipdErrorKind.Timeout },
        { new ElevatedProcessResult(3), UsbipdErrorKind.AccessDenied },
        { new ElevatedProcessResult(4), UsbipdErrorKind.Canceled },
        { new ElevatedProcessResult(1), UsbipdErrorKind.Unknown },
    };

    [Theory]
    [MemberData(nameof(ElevatedFailures))]
    public async Task Elevated_failures_map_to_typed_errors(ElevatedProcessResult result, UsbipdErrorKind expected)
    {
        var elevated = new FakeElevatedRunner(_ => result);

        var act = () => Client(new FakeProcessRunner(_ => FakeProcessRunner.Ok()), elevated).BindAsync("1-2", false, Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(expected);
    }

    [Fact]
    public async Task Mutating_calls_never_overlap()
    {
        var running = 0;
        var maxRunning = 0;
        async Task<T> Track<T>(T value)
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref maxRunning, now);
            await Task.Delay(20, Ct);
            Interlocked.Decrement(ref running);
            return value;
        }

        var detachedState = Fixture.Read("state-empty.json");
        var runner = new FakeProcessRunner((call, _) => call.Arguments[0] == "state"
            ? Task.FromResult(FakeProcessRunner.Ok(detachedState))
            : Track(FakeProcessRunner.Ok()));
        var elevated = new FakeElevatedRunner((_, _) => Track(new ElevatedProcessResult(0)));
        using var client = new UsbipdClient(runner, elevated, Options);

        await Task.WhenAll(
            client.AttachAsync("1-1", Ct),
            client.AttachAsync("1-2", Ct),
            client.DetachAsync("1-3", Ct),
            client.BindAsync("1-4", false, Ct),
            client.UnbindAsync("1-5", Ct),
            client.AttachAsync("1-6", Ct));

        maxRunning.Should().Be(1);
        (runner.Calls.Count(c => c.Arguments[0] != "state") + elevated.Calls.Count).Should().Be(6);
    }

    [Fact]
    public async Task State_reads_are_not_blocked_by_a_running_mutation()
    {
        var attachStarted = new TaskCompletionSource();
        var releaseAttach = new TaskCompletionSource();
        var runner = new FakeProcessRunner(async (call, _) =>
        {
            if (call.Arguments[0] == "attach")
            {
                attachStarted.SetResult();
                await releaseAttach.Task;
                return FakeProcessRunner.Ok();
            }

            return FakeProcessRunner.Ok(Fixture.Read("state-empty.json"));
        });
        using var client = Client(runner);

        var attach = client.AttachAsync("1-3", Ct);
        await attachStarted.Task.WaitAsync(Ct);

        (await client.GetStateAsync(Ct).WaitAsync(TimeSpan.FromSeconds(5), Ct)).Should().BeEmpty();

        releaseAttach.SetResult();
        await attach;
    }

    [Fact]
    public async Task Canceled_waiter_does_not_block_the_queue()
    {
        var releaseFirst = new TaskCompletionSource();
        var runner = new FakeProcessRunner(async (call, _) =>
        {
            if (call.Arguments[2] == "1-1")
            {
                await releaseFirst.Task;
            }

            return FakeProcessRunner.Ok();
        });
        using var client = Client(runner);
        using var cts = new CancellationTokenSource();

        var first = client.AttachAsync("1-1", Ct);
        var second = client.AttachAsync("1-2", cts.Token);
        await cts.CancelAsync();
        await FluentActions.Awaiting(() => second).Should().ThrowAsync<OperationCanceledException>();

        releaseFirst.SetResult();
        await first;
        await client.AttachAsync("1-3", Ct);

        runner.Calls.Select(c => c.Arguments[2]).Should().Equal("1-1", "1-3");
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while (value > (current = Volatile.Read(ref target)))
        {
            if (Interlocked.CompareExchange(ref target, value, current) == current)
            {
                return;
            }
        }
    }
}
