namespace Portlotse.Core.Usbipd;

/// <summary>Severity of a usbipd console message.</summary>
public enum UsbipdMessageLevel
{
    Info,
    Warning,
    Error,
}

/// <summary>One <c>&lt;name&gt;: &lt;level&gt;: &lt;text&gt;</c> line written by usbipd to stderr.</summary>
public sealed record UsbipdMessage(UsbipdMessageLevel Level, string Text);
