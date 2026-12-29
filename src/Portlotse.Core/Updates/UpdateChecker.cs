using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Settings;

namespace Portlotse.Core.Updates;

/// <summary>Compares the running version with the latest release.</summary>
public sealed partial class UpdateChecker
{
    /// <summary>Minimum time between two automatic checks.</summary>
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    private readonly IReleaseSource _source;
    private readonly SettingsService _settings;
    private readonly TimeProvider _timeProvider;
    private readonly string _currentVersion;
    private readonly ILogger<UpdateChecker> _logger;

    /// <param name="source">The releases.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <param name="currentVersion">Version of the running app.</param>
    /// <param name="logger">Logger.</param>
    public UpdateChecker(
        IReleaseSource source, SettingsService settings, TimeProvider timeProvider, string currentVersion, ILogger<UpdateChecker>? logger = null)
    {
        _source = source ?? throw new ArgumentNullException(nameof(source));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _currentVersion = currentVersion ?? throw new ArgumentNullException(nameof(currentVersion));
        _logger = logger ?? NullLogger<UpdateChecker>.Instance;
    }

    /// <summary>
    /// The automatic check: does nothing if it is turned off or GitHub has answered within the last 24 hours. Failures
    /// are only logged.
    /// </summary>
    /// <returns>A newer release, or <c>null</c>.</returns>
    public async Task<AppRelease?> CheckOnStartupAsync(CancellationToken cancellationToken)
    {
        var settings = _settings.Current;
        if (!settings.CheckForUpdates)
        {
            return null;
        }

        // A time in the future means that the clock was changed.
        var elapsed = _timeProvider.GetUtcNow() - settings.LastUpdateCheck;
        if (elapsed >= TimeSpan.Zero && elapsed < Interval)
        {
            LogSkipped(settings.LastUpdateCheck);
            return null;
        }

        return (await CheckAsync(cancellationToken).ConfigureAwait(false)).Update;
    }

    /// <summary>Checks now. Throws only if <paramref name="cancellationToken"/> is canceled.</summary>
    public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken)
    {
        try
        {
            // Not on the caller's thread: looking up the proxy of Windows can block.
            var latest = await Task.Run(() => _source.GetLatestAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            SaveTime();
            LogLatest(latest?.Version, _currentVersion);
            var isNewer = latest is not null
                && ReleaseVersion.TryParse(_currentVersion, out var current)
                && latest.Version.IsNewerThan(current);
            return new UpdateCheckResult(isNewer ? latest : null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Without an answer (e.g. offline), the next start tries again.
            if (ex is HttpRequestException { StatusCode: not null } or InvalidDataException)
            {
                SaveTime();
            }

            LogFailed(ex);
            return new UpdateCheckResult(null, ex.Message);
        }
    }

    private void SaveTime()
    {
        var now = _timeProvider.GetUtcNow();
        _settings.Update(s => s with { LastUpdateCheck = now });
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Latest release: {Latest}, running: {Current}")]
    private partial void LogLatest(ReleaseVersion? latest, string current);

    [LoggerMessage(Level = LogLevel.Debug, Message = "No update check: the last one was at {LastCheck}")]
    private partial void LogSkipped(DateTimeOffset? lastCheck);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Checking for updates failed")]
    private partial void LogFailed(Exception exception);
}

/// <summary>Outcome of <see cref="UpdateChecker.CheckAsync"/>.</summary>
/// <param name="Update">A newer release, or <c>null</c>.</param>
/// <param name="Error">Why the check failed, or <c>null</c>.</param>
public sealed record UpdateCheckResult(AppRelease? Update, string? Error = null);
