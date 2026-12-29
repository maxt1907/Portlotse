namespace Portlotse.Core.Usbipd;

/// <summary>
/// Configuration of <see cref="UsbipdClient"/>.
/// </summary>
public sealed class UsbipdClientOptions
{
    /// <summary>
    /// Path to usbipd.exe. Should be the absolute path resolved by the prerequisite check, because the PATH of the
    /// running process is stale after a fresh install.
    /// </summary>
    public string ExecutablePath { get; set; } = "usbipd";

    public TimeSpan StateTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan VersionTimeout { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan AttachTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan DetachTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Timeout of elevated bind/unbind, counted from the start of the process (after the UAC prompt).</summary>
    public TimeSpan BindTimeout { get; set; } = TimeSpan.FromSeconds(15);

    /// <summary>Added to <see cref="BindTimeout"/> for every device when several are unbound at once.</summary>
    public TimeSpan BatchTimeoutPerDevice { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>How long <see cref="UsbipdClient.DetachAsync"/> waits for the device to show up as not attached.</summary>
    public TimeSpan DetachSettleTimeout { get; set; } = TimeSpan.FromSeconds(5);

    /// <summary>Interval between <c>usbipd state</c> reads while waiting for a detach to settle.</summary>
    public TimeSpan DetachPollInterval { get; set; } = TimeSpan.FromMilliseconds(250);
}
