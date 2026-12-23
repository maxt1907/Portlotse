using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Settings;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;
using Xunit;

namespace Portlotse.Core.Tests.Wsl;

public sealed class WslStarterTests : IDisposable
{
    private static readonly WslStatus Stopped = new(true, ["Fedora"], []);
    private static readonly WslStatus Running = new(true, ["Fedora"], ["Fedora"]);

    private readonly TemporaryDirectory _directory = new();
    private readonly SettingsService _settings;
    private readonly FakeStarter _processes = new();
    private WslStatus _status = Stopped;

    public WslStarterTests()
    {
        _settings = new SettingsService(_directory.File("settings.json"));
        _settings.Update(s => s with { StartWslAutomatically = true });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _settings.Dispose();
        _directory.Dispose();
    }

    private WslStarter Create(TimeSpan? timeout = null) =>
        new(new Status(() => _status), _processes, new FakeSystemEnvironment().Set("SystemRoot", @"C:\Windows"), _settings, TimeProvider.System)
        {
            PollInterval = TimeSpan.FromMilliseconds(5),
            StartTimeout = timeout ?? TimeSpan.FromSeconds(30),
        };

    [Fact]
    public async Task Starts_the_default_distribution_and_keeps_it_running_until_disposed()
    {
        _processes.Started = () => _status = Running;
        var starter = Create();

        await starter.EnsureRunningAsync(Ct);

        _processes.Calls.Should().ContainSingle().Which.Should().EndWith(@"wsl.exe --exec cat");
        _processes.Last!.IsDisposed.Should().BeFalse();

        await starter.EnsureRunningAsync(Ct);
        _processes.Calls.Should().ContainSingle();

        starter.Dispose();
        _processes.Last.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Does_nothing_if_disabled()
    {
        _settings.Update(s => s with { StartWslAutomatically = false });
        using var starter = Create();

        await starter.EnsureRunningAsync(Ct);

        _processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task The_user_can_start_it_even_if_disabled()
    {
        _settings.Update(s => s with { StartWslAutomatically = false });
        _processes.Started = () => _status = Running;
        using var starter = Create();

        await starter.StartAsync(Ct);

        _processes.Calls.Should().ContainSingle();
        _processes.Last!.IsDisposed.Should().BeFalse();
    }

    [Fact]
    public async Task Does_nothing_without_a_distribution()
    {
        _status = new WslStatus(true, [], []);
        using var starter = Create();

        await starter.EnsureRunningAsync(Ct);

        _processes.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task Distribution_that_stops_right_away_is_an_error()
    {
        _processes.Started = () => _processes.Last!.HasExited = true;
        using var starter = Create();

        var act = () => starter.EnsureRunningAsync(Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.WslStartFailed);
        _processes.Last!.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Timeout_is_an_error_and_ends_the_process()
    {
        using var starter = Create(TimeSpan.FromMilliseconds(50));

        var act = () => starter.EnsureRunningAsync(Ct);

        (await act.Should().ThrowAsync<UsbipdException>()).Which.Kind.Should().Be(UsbipdErrorKind.WslStartFailed);
        _processes.Last!.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Canceling_ends_the_process()
    {
        using var starter = Create();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _processes.Started = () => cancel.CancelAfter(20);

        var act = () => starter.EnsureRunningAsync(cancel.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        _processes.Last!.IsDisposed.Should().BeTrue();
    }

    [Fact]
    public async Task Real_process_ends_when_its_input_is_closed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Uses cat.");
        var marker = _directory.File("ended");

        var process = new HeldProcessStarter().Start("/bin/sh", ["-c", $"cat; touch '{marker}'"]);
        await Task.Delay(100, Ct);
        process.HasExited.Should().BeFalse();
        process.Dispose();

        for (var i = 0; i < 100 && !File.Exists(marker); i++)
        {
            await Task.Delay(50, Ct);
        }

        File.Exists(marker).Should().BeTrue();
    }

    private sealed class Status(Func<WslStatus> read) : IWslStatusService
    {
        public Task<WslStatus> GetStatusAsync(CancellationToken cancellationToken) => Task.FromResult(read());
    }

    private sealed class FakeStarter : IHeldProcessStarter
    {
        public List<string> Calls { get; } = [];

        public FakeProcess? Last { get; private set; }

        public Action? Started { get; set; }

        public IHeldProcess Start(string fileName, IReadOnlyList<string> arguments)
        {
            Calls.Add($"{fileName} {string.Join(' ', arguments)}");
            Last = new FakeProcess();
            Started?.Invoke();
            return Last;
        }
    }

    private sealed class FakeProcess : IHeldProcess
    {
        public bool HasExited { get; set; }

        public bool IsDisposed { get; private set; }

        public void Dispose() => IsDisposed = true;
    }
}
