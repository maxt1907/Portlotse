namespace Portlotse.Core.Usbipd;

/// <summary>
/// Thrown by <see cref="IUsbipdClient"/> when usbipd fails. <see cref="Error"/> carries the typed reason.
/// </summary>
public sealed class UsbipdException : Exception
{
    public UsbipdException()
        : this(new UsbipdError(UsbipdErrorKind.Unknown, "usbipd failed.", -1, string.Empty))
    {
    }

    public UsbipdException(string message)
        : this(new UsbipdError(UsbipdErrorKind.Unknown, message, -1, string.Empty))
    {
    }

    public UsbipdException(string message, Exception innerException)
        : this(new UsbipdError(UsbipdErrorKind.Unknown, message, -1, string.Empty), innerException)
    {
    }

    public UsbipdException(UsbipdError error, Exception? innerException = null)
        : base(error?.Message, innerException)
    {
        ArgumentNullException.ThrowIfNull(error);
        Error = error;
    }

    /// <summary>The typed error.</summary>
    public UsbipdError Error { get; }

    /// <summary>Shortcut for <see cref="UsbipdError.Kind"/>.</summary>
    public UsbipdErrorKind Kind => Error.Kind;
}
