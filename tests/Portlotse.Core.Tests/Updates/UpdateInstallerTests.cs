using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using FluentAssertions;
using Portlotse.Core.Processes;
using Portlotse.Core.Tests.TestSupport;
using Portlotse.Core.Updates;
using Xunit;

namespace Portlotse.Core.Tests.Updates;

public sealed class UpdateInstallerTests : IDisposable
{
    private const string AppFolder = @"C:\Users\Jörg Example\AppData\Local\Programs\Portlotse\";

    private static readonly AppRelease Release = GitHubReleaseSource.Parse(GitHubReleaseSourceTests.Latest)!;
    private static readonly SetupFile Setup = Release.Setup!;
    private static readonly byte[] Content = RandomNumberGenerator.GetBytes(300_000);

    private readonly TemporaryDirectory _directory = new();
    private readonly List<HttpMessageHandler> _handlers = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string DownloadFolder => _directory.File("updates");

    public void Dispose()
    {
        _handlers.ForEach(h => h.Dispose());
        _directory.Dispose();
    }

    [Theory]
    [InlineData(AppFolder, true)]
    [InlineData(@"c:\users\jörg example\appdata\local\programs\portlotse", true)]
    [InlineData(@"D:\Tools\Portlotse\", false)]
    [InlineData(null, false)]
    public void Only_the_installed_copy_can_be_updated(string? installFolder, bool expected) =>
        Installer(installation: () => installFolder).CanInstall(Release).Should().Be(expected);

    [Fact]
    public void A_release_without_installer_cannot_be_installed() =>
        Installer().CanInstall(Release with { Setup = null }).Should().BeFalse();

    [Fact]
    public void An_unreadable_registry_counts_as_portable() =>
        Installer(installation: () => throw new UnauthorizedAccessException()).CanInstall(Release).Should().BeFalse();

    [Fact]
    public async Task Downloads_and_verifies_the_installer()
    {
        var progress = new RecordedProgress();

        var path = await Installer(Respond(HashFile(Content), () => new ByteArrayContent(Content))).DownloadAsync(Setup, progress, Token);

        path.Should().Be(Path.Combine(DownloadFolder, "Portlotse-0.1.0-setup-win-x64.exe"));
        (await File.ReadAllBytesAsync(path, Token)).Should().Equal(Content);
        progress.Values.Should().BeInAscendingOrder().And.OnlyHaveUniqueItems().And.EndWith(100);
    }

    [Fact]
    public void Reads_a_published_sha256_file()
    {
        const string Name = "Portlotse-0.1.0-win-x64-setup.exe";

        // The API reports the same hash.
        var hash = UpdateInstaller.ParseHash(Fixture.Read($"github/{Name}.sha256"), Name);

        Fixture.Read("github/release-latest.json").Should().Contain($"\"sha256:{Convert.ToHexStringLower(hash!)}\"");
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html></html>")]
    [InlineData("0000  Portlotse-0.1.0-setup-win-x64.exe")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000  other.exe")]
    [InlineData("000000000000000000000000000000000000000000000000000000000000000x  Portlotse-0.1.0-setup-win-x64.exe")]
    [InlineData("0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task An_invalid_sha256_file_stops_before_the_download(string hashFile)
    {
        var http = Respond(hashFile, () => new ByteArrayContent(Content));

        await ShouldFailAsync(Installer(http), UpdateErrorKind.HashMismatch);

        http.Requests.Should().ContainSingle();
    }

    [Fact]
    public async Task A_different_file_is_rejected_and_deleted()
    {
        var installer = Installer(Respond(HashFile(Content), () => new ByteArrayContent(Content[..^1])));

        await ShouldFailAsync(installer, UpdateErrorKind.HashMismatch);
    }

    [Fact]
    public async Task A_missing_file_is_a_download_error()
    {
        await ShouldFailAsync(Installer(new FakeHttp(_ => FakeHttp.Text("Not Found", HttpStatusCode.NotFound))), UpdateErrorKind.DownloadFailed);
    }

    [Fact]
    public async Task A_stalled_download_is_given_up()
    {
        var installer = Installer(
            Respond(HashFile(Content), () => new StreamContent(new StallingStream(Content[..1000]))), stallTimeout: TimeSpan.FromMilliseconds(200));

        await ShouldFailAsync(installer, UpdateErrorKind.DownloadFailed);
    }

    [Fact]
    public async Task Canceling_deletes_the_partial_file()
    {
        using var cancellation = new CancellationTokenSource();
        var installer = Installer(Respond(HashFile(Content), () =>
        {
            var content = new StreamContent(new StallingStream(Content[..1000]));
            content.Headers.ContentLength = Content.Length;
            return content;
        }));

        var act = () => installer.DownloadAsync(Setup, new RecordedProgress(_ => cancellation.Cancel()), cancellation.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
        Directory.Exists(DownloadFolder).Should().BeFalse();
    }

    [Fact]
    public async Task The_installer_runs_silently_and_starts_the_app_again()
    {
        var processes = new FakeVisibleProcessRunner(_ => new VisibleProcessResult(5));

        var act = () => Installer(processes: processes).InstallAsync(@"C:\updates\setup.exe");

        var error = (await act.Should().ThrowAsync<UpdateException>("the installer has ended, but the app still runs")).Which;
        error.Kind.Should().Be(UpdateErrorKind.InstallerFailed);
        error.Message.Should().Contain("5");
        var call = processes.Calls.Should().ContainSingle().Subject;
        call.FileName.Should().Be(@"C:\updates\setup.exe");
        call.Arguments.Should().Equal("/SILENT", "/NORESTART", "/RELAUNCH=1", @"/LOG=C:\logs\setup.log");
    }

    [Fact]
    public async Task An_installer_that_does_not_start_is_an_error()
    {
        var processes = new FakeVisibleProcessRunner(_ => throw new ProcessStartException("blocked"));

        var act = () => Installer(processes: processes).InstallAsync(@"C:\updates\setup.exe");

        (await act.Should().ThrowAsync<UpdateException>()).Which.Kind.Should().Be(UpdateErrorKind.InstallerFailed);
    }

    [Fact]
    public void Deleting_downloads_is_possible_at_any_time()
    {
        var installer = Installer();
        installer.DeleteDownloads();
        Directory.CreateDirectory(DownloadFolder);
        File.WriteAllText(Path.Combine(DownloadFolder, "old-setup.exe"), string.Empty);

        installer.DeleteDownloads();

        Directory.Exists(DownloadFolder).Should().BeFalse();
    }

    private async Task ShouldFailAsync(UpdateInstaller installer, UpdateErrorKind kind)
    {
        var act = () => installer.DownloadAsync(Setup, null, Token);

        (await act.Should().ThrowAsync<UpdateException>()).Which.Kind.Should().Be(kind);
        Directory.Exists(DownloadFolder).Should().BeFalse();
    }

    private static string HashFile(byte[] content) => $"{Convert.ToHexStringLower(SHA256.HashData(content))}  {Setup.FileName}\r\n";

    private static FakeHttp Respond(string hashFile, Func<HttpContent> setup) => new(request =>
        request.RequestUri == Setup.HashLocation ? FakeHttp.Text(hashFile)
        : request.RequestUri == Setup.Location ? new HttpResponseMessage { Content = setup() }
        : FakeHttp.Text(string.Empty, HttpStatusCode.NotFound));

    private UpdateInstaller Installer(
        FakeHttp? http = null, Func<string?>? installation = null, FakeVisibleProcessRunner? processes = null, TimeSpan? stallTimeout = null)
    {
        var handler = http ?? new FakeHttp(_ => throw new InvalidOperationException("No request expected."));
        _handlers.Add(handler);
        return new UpdateInstaller(
            new HttpClient(handler, disposeHandler: false),
            new FakeInstallation(installation ?? (() => AppFolder)),
            processes ?? new FakeVisibleProcessRunner(_ => throw new InvalidOperationException("No process expected.")),
            new UpdatePaths(AppFolder, DownloadFolder, @"C:\logs\setup.log"))
        {
            StallTimeout = stallTimeout ?? TimeSpan.FromSeconds(30),
        };
    }

    private sealed class FakeInstallation(Func<string?> folder) : IInstallationSource
    {
        public string? GetInstallFolder() => folder();
    }

    private sealed class RecordedProgress(Action<int>? onReport = null) : IProgress<int>
    {
        public ConcurrentQueue<int> Values { get; } = new();

        public void Report(int value)
        {
            Values.Enqueue(value);
            onReport?.Invoke(value);
        }
    }
}
