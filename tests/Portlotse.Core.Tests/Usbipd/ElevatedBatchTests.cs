using System.Diagnostics;
using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Xunit;

namespace Portlotse.Core.Tests.Usbipd;

public class ElevatedBatchTests
{
    private const string Usbipd = @"C:\Program Files\usbipd-win\usbipd.exe";
    private const string Cmd = @"C:\Windows\System32\cmd.exe";

    private static readonly Guid A = new("00000000-0000-4000-8000-00000000000a");
    private static readonly Guid B = new("00000000-0000-4000-8000-00000000000b");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static (UsbipdClient Client, FakeElevatedRunner Runner) Create(string path)
    {
        var runner = new FakeElevatedRunner(_ => new ElevatedProcessResult(0));
        var client = new UsbipdClient(
            new FakeProcessRunner(_ => FakeProcessRunner.Ok()),
            runner,
            new UsbipdClientOptions { ExecutablePath = path },
            environment: new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows").WithFile(Cmd));
        return (client, runner);
    }

    [Fact]
    public async Task Several_devices_need_one_elevated_process()
    {
        var (client, runner) = Create(Usbipd);
        using (client)
        {
            await client.UnbindByGuidsAsync([A, B], Ct);
        }

        var call = runner.Calls.Should().ContainSingle().Subject;
        call.FileName.Should().Be(Cmd);
        call.Arguments.Should().Equal("/d", "/c", "for", "%g", "in", $"({A}", $"{B})", "do", Usbipd, "unbind", "--guid", "%g");
        call.Timeout.Should().Be(TimeSpan.FromSeconds(25));
    }

    [Fact]
    public async Task A_single_device_does_not_need_cmd()
    {
        var (client, runner) = Create(Usbipd);
        using (client)
        {
            await client.UnbindByGuidsAsync([A], Ct);
        }

        runner.Calls.Should().ContainSingle().Which.FileName.Should().Be(Usbipd);
    }

    [Fact]
    public async Task Unusual_paths_never_reach_cmd()
    {
        var (client, runner) = Create(@"C:\a&b\usbipd.exe");
        using (client)
        {
            await client.UnbindByGuidsAsync([A, B], Ct);
        }

        runner.Calls.Should().HaveCount(2).And.OnlyContain(c => c.FileName == @"C:\a&b\usbipd.exe");
    }

    [Fact]
    public async Task Long_lists_are_split()
    {
        var (client, runner) = Create(Usbipd);
        using (client)
        {
            await client.UnbindByGuidsAsync(Enumerable.Repeat(A, 151).ToList(), Ct);
        }

        runner.Calls.Should().HaveCount(2);
        runner.Calls.Should().OnlyContain(c => c.Arguments.Sum(a => a.Length + 3) < 8191);
    }

    [Theory]
    [InlineData(Usbipd, true)]
    [InlineData(@"C:\Program Files (x86)\usbipd-win\usbipd.exe", true)]
    [InlineData(@"D:\tools\usbipd.exe", true)]
    [InlineData(@"C:\tools(1)\usbipd.exe", false)]
    [InlineData(@"C:\100% tools\usbipd.exe", false)]
    [InlineData(@"C:\a b & c\usbipd.exe", false)]
    [InlineData("C:\\a \" b\\usbipd.exe", false)]
    public void Recognizes_paths_cmd_takes_literally(string path, bool expected)
    {
        ElevatedBatch.IsSafePath(path).Should().Be(expected);
    }

    /// <summary>Checks quoting and expansion against the real cmd.exe, with a copy of curl.exe instead of usbipd.</summary>
    [Fact]
    public async Task Real_cmd_runs_the_program_once_per_guid()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Needs cmd.exe.");
        var directory = Directory.CreateTempSubdirectory("Portlotse (test) ").FullName;
        try
        {
            var program = Path.Combine(directory, "usbipd.exe");
            File.Copy(Path.Combine(Environment.SystemDirectory, "curl.exe"), program);
            var startInfo = new ProcessStartInfo("cmd.exe") { RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in ElevatedBatch.UnbindArguments(program, [A, B]))
            {
                startInfo.ArgumentList.Add(argument);
            }

            using var process = Process.Start(startInfo)!;
            var output = process.StandardOutput.ReadToEndAsync(Ct);
            var error = process.StandardError.ReadToEndAsync(Ct);
            await process.WaitForExitAsync(Ct);

            // cmd.exe echoes every command it runs.
            (await output).Should().Contain($"\"{program}\" unbind --guid {A}").And.Contain($"\"{program}\" unbind --guid {B}");

            // curl rejects the option without doing anything: proof that it really ran, twice.
            var errors = (await error).Split('\n').Where(l => l.Contains("option --guid", StringComparison.Ordinal));
            errors.Should().HaveCount(2);
            process.ExitCode.Should().Be(2);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
