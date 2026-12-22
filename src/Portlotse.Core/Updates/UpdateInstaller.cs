using System.Security;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Processes;

namespace Portlotse.Core.Updates;

/// <summary>Where <see cref="UpdateInstaller"/> finds and puts files.</summary>
/// <param name="AppFolder">Folder of the running app.</param>
/// <param name="DownloadFolder">Folder for the installer. Belongs to <see cref="UpdateInstaller"/>, which deletes it.</param>
/// <param name="LogFile">Log of the installer.</param>
public sealed record UpdatePaths(string AppFolder, string DownloadFolder, string LogFile);

/// <summary>Downloads the installer of a release, verifies it and runs it.</summary>
public sealed partial class UpdateInstaller
{
    /// <summary>The installer ends Portlotse long before that.</summary>
    private static readonly TimeSpan InstallTimeout = TimeSpan.FromMinutes(10);

    private readonly HttpClient _client;
    private readonly IInstallationSource _installation;
    private readonly IVisibleProcessRunner _processes;
    private readonly UpdatePaths _paths;
    private readonly ILogger<UpdateInstaller> _logger;

    public UpdateInstaller(
        HttpClient client,
        IInstallationSource installation,
        IVisibleProcessRunner processes,
        UpdatePaths paths,
        ILogger<UpdateInstaller>? logger = null)
    {
        _client = client ?? throw new ArgumentNullException(nameof(client));
        _installation = installation ?? throw new ArgumentNullException(nameof(installation));
        _processes = processes ?? throw new ArgumentNullException(nameof(processes));
        _paths = paths ?? throw new ArgumentNullException(nameof(paths));
        _logger = logger ?? NullLogger<UpdateInstaller>.Instance;
    }

    /// <summary>The download is given up if no data arrives for this time.</summary>
    internal TimeSpan StallTimeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Whether the release can replace the running app. A portable copy cannot be updated, even if Portlotse is also
    /// installed somewhere else.
    /// </summary>
    public bool CanInstall(AppRelease release)
    {
        ArgumentNullException.ThrowIfNull(release);
        if (release.Setup is null)
        {
            return false;
        }

        try
        {
            return _installation.GetInstallFolder() is { } folder
                && string.Equals(Normalize(folder), Normalize(_paths.AppFolder), StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            LogInstallationUnknown(ex);
            return false;
        }

        static string Normalize(string path) => path.Replace('/', '\\').TrimEnd('\\');
    }

    /// <summary>Downloads the installer and compares it with its SHA256 file.</summary>
    /// <param name="setup">The installer.</param>
    /// <param name="progress">Receives whole percentages, if the size is known.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <returns>Path of the verified installer.</returns>
    /// <exception cref="UpdateException">The download failed or the file is not the published one.</exception>
    /// <exception cref="OperationCanceledException">Canceled.</exception>
    public async Task<string> DownloadAsync(SetupFile setup, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(setup);
        var path = Path.Combine(_paths.DownloadFolder, setup.FileName);
        var isVerified = false;
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            // Not on the caller's thread: looking up the proxy of Windows can block, and so can the disk.
            var (expected, actual) = await Task.Run(
                async () =>
                {
                    stall.CancelAfter(StallTimeout);
                    var hashFile = await _client.GetStringAsync(setup.HashLocation, stall.Token).ConfigureAwait(false);
                    var hash = ParseHash(hashFile, setup.FileName)
                        ?? throw new UpdateException($"The SHA256 file of {setup.FileName} is not valid.") { Kind = UpdateErrorKind.HashMismatch };
                    return (hash, await DownloadFileAsync(setup.Location, path, progress, stall).ConfigureAwait(false));
                },
                CancellationToken.None).ConfigureAwait(false);
            if (!CryptographicOperations.FixedTimeEquals(expected, actual))
            {
                throw new UpdateException(
                    $"{setup.FileName} has the SHA256 hash {Convert.ToHexStringLower(actual)} instead of {Convert.ToHexStringLower(expected)}.")
                {
                    Kind = UpdateErrorKind.HashMismatch,
                };
            }

            isVerified = true;
            LogVerified(path);
            return path;
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException("The server did not answer in time.", ex) { Kind = UpdateErrorKind.DownloadFailed };
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or UnauthorizedAccessException)
        {
            throw new UpdateException(ex.Message, ex) { Kind = UpdateErrorKind.DownloadFailed };
        }
        finally
        {
            if (!isVerified)
            {
                DeleteDownloads();
            }
        }
    }

    /// <summary>
    /// Runs the verified installer. It ends Portlotse (<c>--exit</c>), replaces its files and starts it again, so this
    /// normally never returns.
    /// </summary>
    /// <exception cref="UpdateException">The installer has ended, but Portlotse is still running.</exception>
    public async Task InstallAsync(string setupPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(setupPath);
        VisibleProcessResult result;
        try
        {
            // /SILENT shows only the progress, and a message if something fails: Portlotse is no longer there to do that.
            // /RELAUNCH is an option of installer/Portlotse.iss.
            result = await _processes.RunAsync(
                setupPath, ["/SILENT", "/NORESTART", "/RELAUNCH=1", $"/LOG={_paths.LogFile}"], InstallTimeout, CancellationToken.None)
                .ConfigureAwait(false);
        }
        catch (ProcessStartException ex)
        {
            throw new UpdateException(ex.Message, ex) { Kind = UpdateErrorKind.InstallerFailed };
        }

        throw new UpdateException(
            result.TimedOut ? "The installer did not finish in time." : $"The installer ended with exit code {result.ExitCode}.")
        {
            Kind = UpdateErrorKind.InstallerFailed,
        };
    }

    /// <summary>
    /// Deletes earlier downloads. The installer that has just started this app may still be running; then it is deleted at
    /// the next start.
    /// </summary>
    public void DeleteDownloads()
    {
        try
        {
            if (Directory.Exists(_paths.DownloadFolder))
            {
                Directory.Delete(_paths.DownloadFolder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogDeleteFailed(ex, _paths.DownloadFolder);
        }
    }

    /// <summary>Reads <c>&lt;hash&gt;  &lt;file name&gt;</c>, as written by <c>package.ps1</c> and <c>sha256sum</c>.</summary>
    internal static byte[]? ParseHash(string text, string fileName)
    {
        var parts = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 2
            && parts[0].Length == SHA256.HashSizeInBytes * 2
            && parts[0].All(char.IsAsciiHexDigit)
            && string.Equals(parts[1].TrimStart('*'), fileName, StringComparison.OrdinalIgnoreCase)
                ? Convert.FromHexString(parts[0])
                : null;
    }

    /// <summary>Saves the file and returns the SHA256 hash of what was received.</summary>
    private async Task<byte[]> DownloadFileAsync(Uri location, string path, IProgress<int>? progress, CancellationTokenSource stall)
    {
        LogDownloading(location);
        stall.CancelAfter(StallTimeout);
        using var response = await _client.GetAsync(location, HttpCompletionOption.ResponseHeadersRead, stall.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var size = response.Content.Headers.ContentLength;

        Directory.CreateDirectory(_paths.DownloadFolder);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var source = await response.Content.ReadAsStreamAsync(stall.Token).ConfigureAwait(false);
        await using (source.ConfigureAwait(false))
        {
            var target = File.Create(path);
            await using (target.ConfigureAwait(false))
            {
                var buffer = new byte[128 * 1024];
                long received = 0;
                var reported = -1;
                while (true)
                {
                    stall.CancelAfter(StallTimeout);
                    var count = await source.ReadAsync(buffer, stall.Token).ConfigureAwait(false);
                    if (count == 0)
                    {
                        return hash.GetHashAndReset();
                    }

                    hash.AppendData(buffer, 0, count);
                    await target.WriteAsync(buffer.AsMemory(0, count), stall.Token).ConfigureAwait(false);
                    received += count;
                    if (size > 0 && (int)(received * 100 / size.Value) is var percent && percent != reported)
                    {
                        reported = percent;
                        progress?.Report(percent);
                    }
                }
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Downloading {Location}")]
    private partial void LogDownloading(Uri location);

    [LoggerMessage(Level = LogLevel.Information, Message = "The SHA256 hash of {Path} is correct")]
    private partial void LogVerified(string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot find out whether Portlotse was installed; treating it as portable")]
    private partial void LogInstallationUnknown(Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Cannot delete {Folder} yet")]
    private partial void LogDeleteFailed(Exception exception, string folder);
}
