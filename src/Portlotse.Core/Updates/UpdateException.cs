namespace Portlotse.Core.Updates;

/// <summary>What went wrong while installing an update.</summary>
public enum UpdateErrorKind
{
    /// <summary>The installer could not be downloaded or saved.</summary>
    DownloadFailed,

    /// <summary>The downloaded file is not the one that was published.</summary>
    HashMismatch,

    /// <summary>The installer did not start, or it ended without replacing the running app.</summary>
    InstallerFailed,
}

/// <summary>An update could not be installed.</summary>
public sealed class UpdateException : Exception
{
    public UpdateException()
    {
    }

    public UpdateException(string message)
        : base(message)
    {
    }

    public UpdateException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public UpdateErrorKind Kind { get; init; }
}
