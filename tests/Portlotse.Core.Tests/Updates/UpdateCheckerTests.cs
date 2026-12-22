using System.Net;
using FluentAssertions;
using Microsoft.Extensions.Time.Testing;
using Portlotse.Core.Settings;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Updates;
using Xunit;

namespace Portlotse.Core.Tests.Updates;

public sealed class UpdateCheckerTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _time = new(Now);
    private readonly SettingsService _settings = new(new AppSettings());
    private readonly FakeSource _source = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _settings.Dispose();

    [Fact]
    public async Task Reports_a_newer_release()
    {
        var update = await Checker("0.0.9").CheckOnStartupAsync(Token);

        update.Should().Be(_source.Release);
        _settings.Current.LastUpdateCheck.Should().Be(Now);
    }

    [Theory]
    [InlineData("0.1.0")]
    [InlineData("0.1.1-nightly.5+abc1234")]
    [InlineData("unknown")]
    public async Task Reports_nothing_if_the_running_version_is_not_older(string current)
    {
        (await Checker(current).CheckOnStartupAsync(Token)).Should().BeNull();
        (await Checker(current).CheckAsync(Token)).Should().Be(new UpdateCheckResult(null));
    }

    [Fact]
    public async Task Without_a_release_there_is_no_update()
    {
        _source.Answer = () => null;

        (await Checker().CheckAsync(Token)).Should().Be(new UpdateCheckResult(null));
    }

    [Fact]
    public async Task Checks_automatically_once_in_24_hours()
    {
        var checker = Checker();
        await checker.CheckOnStartupAsync(Token);
        _time.Advance(TimeSpan.FromHours(24) - TimeSpan.FromSeconds(1));

        (await checker.CheckOnStartupAsync(Token)).Should().BeNull();
        _source.Calls.Should().Be(1);

        _time.Advance(TimeSpan.FromSeconds(1));
        (await checker.CheckOnStartupAsync(Token)).Should().NotBeNull();
        _source.Calls.Should().Be(2);
    }

    [Fact]
    public async Task A_last_check_in_the_future_does_not_stop_the_check()
    {
        _settings.Update(s => s with { LastUpdateCheck = Now.AddYears(1) });

        await Checker().CheckOnStartupAsync(Token);

        _source.Calls.Should().Be(1);
        _settings.Current.LastUpdateCheck.Should().Be(Now);
    }

    [Fact]
    public async Task Turned_off_only_the_button_checks()
    {
        _settings.Update(s => s with { CheckForUpdates = false });

        (await Checker().CheckOnStartupAsync(Token)).Should().BeNull();
        _source.Calls.Should().Be(0);

        (await Checker().CheckAsync(Token)).Update.Should().NotBeNull();
    }

    [Fact]
    public async Task The_button_checks_at_any_time()
    {
        await Checker().CheckAsync(Token);
        await Checker().CheckAsync(Token);

        _source.Calls.Should().Be(2);
    }

    [Fact]
    public async Task Offline_is_silent_and_the_next_start_tries_again()
    {
        _source.Answer = () => throw new HttpRequestException("No such host is known.");

        (await Checker().CheckOnStartupAsync(Token)).Should().BeNull();
        (await Checker().CheckAsync(Token)).Error.Should().Be("No such host is known.");

        _settings.Current.LastUpdateCheck.Should().BeNull();
    }

    [Fact]
    public async Task A_timeout_is_an_error_and_not_a_cancellation()
    {
        _source.Answer = () => throw new TaskCanceledException("The request timed out.");

        (await Checker().CheckAsync(Token)).Error.Should().Be("The request timed out.");
    }

    [Fact]
    public async Task An_error_from_GitHub_counts_as_a_check()
    {
        _source.Answer = () => throw new HttpRequestException("rate limit", null, HttpStatusCode.Forbidden);

        (await Checker().CheckOnStartupAsync(Token)).Should().BeNull();

        _settings.Current.LastUpdateCheck.Should().Be(Now);
    }

    [Fact]
    public async Task Cancellation_is_passed_on()
    {
        using var canceled = new CancellationTokenSource();
        await canceled.CancelAsync();

        var act = () => Checker().CheckAsync(canceled.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void The_settings_are_saved_and_on_by_default()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("settings.json");
        using (var service = new SettingsService(path))
        {
            service.Current.CheckForUpdates.Should().BeTrue();
            service.Update(s => s with { CheckForUpdates = false, LastUpdateCheck = Now });
        }

        using var reloaded = new SettingsService(path);
        reloaded.Current.CheckForUpdates.Should().BeFalse();
        reloaded.Current.LastUpdateCheck.Should().Be(Now);
    }

    private UpdateChecker Checker(string currentVersion = "0.0.1") => new(_source, _settings, _time, currentVersion);

    private sealed class FakeSource : IReleaseSource
    {
        public FakeSource() => Answer = () => Release;

        public AppRelease Release { get; } = GitHubReleaseSource.Parse(Fixture.Read("github/release-latest.json"))!;

        public Func<AppRelease?> Answer { get; set; }

        public int Calls { get; private set; }

        public Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(Answer());
        }
    }
}
