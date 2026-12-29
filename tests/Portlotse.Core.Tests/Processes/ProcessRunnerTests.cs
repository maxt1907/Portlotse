using System.Diagnostics;
using System.Text;
using FluentAssertions;
using Portlotse.Core.Processes;
using Xunit;

namespace Portlotse.Core.Tests.Processes;

/// <summary>Runs real processes: <c>/bin/sh</c> on Linux, <c>cmd.exe</c> on Windows.</summary>
public class ProcessRunnerTests
{
    private static readonly ProcessRunner Runner = new();
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(30);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (string File, string[] Args) Shell(string unix, string windows) =>
        OperatingSystem.IsWindows() ? ("cmd.exe", ["/d", "/c", windows]) : ("/bin/sh", ["-c", unix]);

    private static (string File, string[] Args) Sleep30 =>
        Shell("sleep 30", "ping -n 30 127.0.0.1 >NUL");

    [Fact]
    public async Task Captures_stdout_stderr_and_exit_code()
    {
        var (file, args) = Shell("echo out; echo err 1>&2; exit 3", "echo out& echo err 1>&2& exit 3");

        var result = await Runner.RunAsync(file, args, Long, Ct);

        result.ExitCode.Should().Be(3);
        result.TimedOut.Should().BeFalse();
        result.StdOut.Trim().Should().Be("out");
        result.StdErr.Trim().Should().Be("err");
    }

    [Fact]
    public async Task Timeout_kills_the_process_and_reports_timed_out()
    {
        var (file, args) = Sleep30;
        var stopwatch = Stopwatch.StartNew();

        var result = await Runner.RunAsync(file, args, TimeSpan.FromMilliseconds(300), Ct);

        result.TimedOut.Should().BeTrue();
        result.ExitCode.Should().Be(-1);
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Cancellation_kills_the_process_and_throws()
    {
        var (file, args) = Sleep30;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        cts.CancelAfter(TimeSpan.FromMilliseconds(300));
        var stopwatch = Stopwatch.StartNew();

        var act = () => Runner.RunAsync(file, args, Long, cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        stopwatch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Already_canceled_token_throws_without_starting()
    {
        var act = () => Runner.RunAsync("does-not-matter", [], Long, new CancellationToken(canceled: true));

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Missing_executable_throws_process_start_exception()
    {
        var missing = Path.Combine(Path.GetTempPath(), "portlotse-" + Guid.NewGuid().ToString("N"), "usbipd.exe");

        var act = () => Runner.RunAsync(missing, [], Long, Ct);

        (await act.Should().ThrowAsync<ProcessStartException>()).Which.FileName.Should().Be(missing);
    }

    [Fact]
    public async Task Does_not_wait_for_stdin()
    {
        var (file, args) = Shell("cat; echo done", "more & echo done");

        var result = await Runner.RunAsync(file, args, TimeSpan.FromSeconds(10), Ct);

        result.TimedOut.Should().BeFalse();
        result.StdOut.Should().Contain("done");
    }

    [Fact]
    public async Task Arguments_are_passed_individually_without_reinterpretation()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "cmd.exe re-parses its command line; quoting is covered by ProcessStartInfo.ArgumentList.");

        var result = await Runner.RunAsync("/bin/sh", ["-c", "printf '%s|' \"$@\"", "sh", "a b", "c\"d", "$HOME", "--busid"], Long, Ct);

        result.StdOut.Should().Be("a b|c\"d|$HOME|--busid|");
    }

    [Fact]
    public async Task Decodes_utf8_by_default_and_honours_custom_encoding()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "cmd.exe writes in the OEM code page.");

        var utf8 = await Runner.RunAsync("/bin/sh", ["-c", "printf 'Ger\\303\\244t'"], Long, Ct);
        var utf16 = await Runner.RunAsync("/bin/sh", ["-c", "printf 'W\\000S\\000L\\000'"], Long, Ct, Encoding.Unicode);

        utf8.StdOut.Should().Be("Gerät");
        utf16.StdOut.Should().Be("WSL");
    }
}
