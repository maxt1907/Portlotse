using Portlotse.Core.Updates;

namespace Portlotse.Core.Demo;

/// <summary><see cref="IReleaseSource"/> for demo mode: no calls to GitHub, a new release only with <c>--demo-update</c>.</summary>
public sealed class DemoReleaseSource(bool hasUpdate) : IReleaseSource
{
    /// <inheritdoc />
    public Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken) => Task.FromResult(hasUpdate
        ? new AppRelease(new ReleaseVersion(new Version(99, 0, 0), false), new Uri("https://github.com/maxt1907/Portlotse/releases"), Setup: null)
        : null);
}

/// <summary><see cref="IInstallationSource"/> for demo mode: like the portable version, so nothing is ever installed.</summary>
public sealed class DemoInstallationSource : IInstallationSource
{
    /// <inheritdoc />
    public string? GetInstallFolder() => null;
}
