using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Portlotse.Core.Updates;

/// <summary><see cref="IReleaseSource"/> based on the GitHub API, without signing in.</summary>
public sealed partial class GitHubReleaseSource(HttpClient client) : IReleaseSource
{
    /// <summary>
    /// GitHub leaves out drafts and pre-releases here. No <c>X-GitHub-Api-Version</c> is sent: GitHub rejects versions it
    /// has retired, and an old Portlotse must still find updates.
    /// </summary>
    public static Uri LatestRelease { get; } = new("https://api.github.com/repos/maxt1907/Portlotse/releases/latest");

    /// <summary>
    /// The client for the check and for downloads. The timeout applies until the headers have arrived, or for small
    /// answers until all of it has.
    /// </summary>
    public static HttpClient CreateClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All })
        {
            Timeout = TimeSpan.FromSeconds(15),
            MaxResponseContentBufferSize = 1024 * 1024,
        };

        // GitHub requires a name. Nothing else is sent, not even the version.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("Portlotse");
        return client;
    }

    /// <inheritdoc />
    public async Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, LatestRelease);
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        return Parse(await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
    }

    /// <summary>Reads a release; drafts and pre-releases give <c>null</c>.</summary>
    /// <exception cref="InvalidDataException">The answer cannot be understood.</exception>
    internal static AppRelease? Parse(string json)
    {
        GitHubRelease? release;
        try
        {
            release = JsonSerializer.Deserialize(json, GitHubJsonContext.Default.GitHubRelease);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("The answer from GitHub is not valid JSON.", ex);
        }

        if (release is { Draft: true } or { Prerelease: true })
        {
            return null;
        }

        if (!ReleaseVersion.TryParse(release?.TagName, out var version) || TrustedUri(release?.HtmlUrl) is not { } page)
        {
            throw new InvalidDataException($"The answer from GitHub is not a release of Portlotse (tag '{release?.TagName}').");
        }

        if (version.IsPrerelease)
        {
            return null;
        }

        return new AppRelease(version, page, FindSetup(release!.Assets ?? []));
    }

    /// <summary>
    /// The first installer that comes with a SHA256 file. Found by the end of its name, so installed versions still find it
    /// if the rest changes.
    /// </summary>
    private static SetupFile? FindSetup(IReadOnlyList<GitHubAsset?> assets)
    {
        foreach (var asset in assets)
        {
            if (asset?.Name is { } name
                && SetupName().IsMatch(name)
                && TrustedUri(asset.BrowserDownloadUrl) is { } location
                && assets.FirstOrDefault(a => a?.Name == name + ".sha256") is { } hash
                && TrustedUri(hash.BrowserDownloadUrl) is { } hashLocation)
            {
                return new SetupFile(name, location, hashLocation);
            }
        }

        return null;
    }

    /// <summary><c>*-setup-win-x64.exe</c>. The file is saved under this name, so it must not contain a path.</summary>
    [GeneratedRegex(@"\A[A-Za-z0-9._+-]+-setup-win-x64\.exe\z", RegexOptions.CultureInvariant)]
    private static partial Regex SetupName();

    /// <summary>These addresses are opened in the browser or run as a program.</summary>
    private static Uri? TrustedUri(string? text) =>
        Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)
            ? uri
            : null;
}

internal sealed record GitHubRelease
{
    public string? TagName { get; init; }

    public string? HtmlUrl { get; init; }

    public bool Draft { get; init; }

    public bool Prerelease { get; init; }

    public IReadOnlyList<GitHubAsset?>? Assets { get; init; }
}

internal sealed record GitHubAsset
{
    public string? Name { get; init; }

    public string? BrowserDownloadUrl { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower)]
[JsonSerializable(typeof(GitHubRelease))]
internal sealed partial class GitHubJsonContext : JsonSerializerContext
{
}
