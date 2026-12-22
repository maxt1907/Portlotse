namespace Portlotse.Core.Updates;

/// <summary>Knows the latest release.</summary>
public interface IReleaseSource
{
    /// <summary>The latest release that is not a pre-release, or <c>null</c> if there is none.</summary>
    /// <exception cref="HttpRequestException">No connection, or an unexpected answer (then with a status code).</exception>
    /// <exception cref="InvalidDataException">The answer cannot be understood.</exception>
    /// <exception cref="OperationCanceledException">Canceled, or no answer in time.</exception>
    Task<AppRelease?> GetLatestAsync(CancellationToken cancellationToken);
}
