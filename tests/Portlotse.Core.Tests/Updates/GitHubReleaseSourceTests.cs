using System.Net;
using FluentAssertions;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Updates;
using Xunit;

namespace Portlotse.Core.Tests.Updates;

/// <summary>
/// The files in <c>Fixtures/github</c> are unchanged answers of the GitHub API. The installer of 0.1.0 still had another
/// name, so <see cref="Latest"/> replaces that.
/// </summary>
public class GitHubReleaseSourceTests
{
    internal static readonly string Latest = Fixture.Read("github/release-latest.json")
        .Replace("win-x64-setup.exe", "setup-win-x64.exe", StringComparison.Ordinal);

    [Fact]
    public async Task Reads_the_latest_release()
    {
        using var http = new FakeHttp(_ => FakeHttp.Text(Latest));

        var release = await GetLatestAsync(http);

        const string Files = "https://github.com/maxt1907/Portlotse/releases/download/v0.1.0/";
        release.Should().Be(new AppRelease(
            new ReleaseVersion(new Version(0, 1, 0), false),
            new Uri("https://github.com/maxt1907/Portlotse/releases/tag/v0.1.0"),
            new SetupFile(
                "Portlotse-0.1.0-setup-win-x64.exe",
                new Uri(Files + "Portlotse-0.1.0-setup-win-x64.exe"),
                new Uri(Files + "Portlotse-0.1.0-setup-win-x64.exe.sha256"))));
        http.Requests.Should().ContainSingle().Which.RequestUri.Should().Be("https://api.github.com/repos/maxt1907/Portlotse/releases/latest");
    }

    [Fact]
    public void Requests_only_say_the_name_of_the_app()
    {
        using var client = GitHubReleaseSource.CreateClient();

        client.DefaultRequestHeaders.Should().ContainSingle().Which.Value.Should().Equal("Portlotse");
    }

    [Fact]
    public async Task No_release_yet()
    {
        using var http = new FakeHttp(_ => FakeHttp.Text(Fixture.Read("github/not-found.json"), HttpStatusCode.NotFound));

        (await GetLatestAsync(http)).Should().BeNull();
    }

    [Fact]
    public async Task Other_answers_throw_with_the_status_code()
    {
        using var http = new FakeHttp(_ => FakeHttp.Text("{}", HttpStatusCode.Forbidden));

        var act = () => GetLatestAsync(http);

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public void Nightly_is_ignored() => GitHubReleaseSource.Parse(Fixture.Read("github/release-nightly.json")).Should().BeNull();

    [Theory]
    [InlineData("\"prerelease\":false", "\"prerelease\":true")]
    [InlineData("\"draft\":false", "\"draft\":true")]
    [InlineData("\"tag_name\":\"v0.1.0\"", "\"tag_name\":\"v0.2.0-beta.1\"")]
    public void Drafts_and_prereleases_are_ignored(string old, string @new) =>
        GitHubReleaseSource.Parse(Replace(old, @new)).Should().BeNull();

    [Theory]
    [InlineData("-setup-win-x64.exe\"", "-setup-win-x64.msi\"")]
    [InlineData("-setup-win-x64.exe\"", "-setup-win-arm64.exe\"")]
    [InlineData("-setup-win-x64.exe.sha256\"", "-setup-win-x64.exe.md5\"")]
    [InlineData("\"name\":\"Portlotse-0.1.0", "\"name\":\"../Portlotse-0.1.0")]
    [InlineData("\"name\":\"Portlotse-0.1.0", "\"name\":\"C:\\\\Portlotse-0.1.0")]
    [InlineData("https://github.com/maxt1907/Portlotse/releases/download/", "https://example.com/")]
    [InlineData("https://github.com/maxt1907/Portlotse/releases/download/", "http://github.com/")]
    public void Without_a_trusted_installer_and_hash_only_the_page_is_left(string old, string @new)
    {
        var release = GitHubReleaseSource.Parse(Replace(old, @new));

        release!.Setup.Should().BeNull();
        release.Page.Should().Be("https://github.com/maxt1907/Portlotse/releases/tag/v0.1.0");
    }

    [Fact]
    public void The_installer_is_found_by_the_end_of_its_name()
    {
        var release = GitHubReleaseSource.Parse(Replace("Portlotse-0.1.0-setup", "Portlotse_v0.1.0-user-setup"));

        release!.Setup!.FileName.Should().Be("Portlotse_v0.1.0-user-setup-win-x64.exe");
        release.Setup.HashLocation.ToString().Should().EndWith("/Portlotse_v0.1.0-user-setup-win-x64.exe.sha256");
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("<html></html>")]
    [InlineData("""{ "tag_name": "v1.0.0", "html_url": "file:///C:/Windows/System32/calc.exe" }""")]
    [InlineData("""{ "tag_name": "latest", "html_url": "https://github.com/maxt1907/Portlotse" }""")]
    public void Unexpected_content_throws(string json)
    {
        var act = () => GitHubReleaseSource.Parse(json);

        act.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void Missing_assets_are_no_error() =>
        GitHubReleaseSource.Parse("""{ "tag_name": "v1.0.0", "html_url": "https://github.com/maxt1907/Portlotse", "assets": [null] }""")!
            .Setup.Should().BeNull();

    private static string Replace(string old, string @new)
    {
        Latest.Should().Contain(old);
        return Latest.Replace(old, @new, StringComparison.Ordinal);
    }

    private static async Task<AppRelease?> GetLatestAsync(FakeHttp http)
    {
        using var client = new HttpClient(http, disposeHandler: false);
        return await new GitHubReleaseSource(client).GetLatestAsync(TestContext.Current.CancellationToken);
    }
}
