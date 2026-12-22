namespace Portlotse.Core.Devices;

/// <summary>Reports that USB devices were plugged in or removed (without saying which).</summary>
public interface IDeviceChangeSource
{
    /// <summary>Raised on an arbitrary thread, often several times per physical change. Handlers must return quickly.</summary>
    event EventHandler? Changed;

    /// <summary>Starts listening. Idempotent. Never throws: without notifications, polling still works.</summary>
    void Start();
}

/// <summary>A source without events (demo mode).</summary>
public sealed class NullDeviceChangeSource : IDeviceChangeSource
{
    /// <inheritdoc />
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    /// <inheritdoc />
    public void Start()
    {
    }
}
