namespace Portlotse.Core.Usbipd;

/// <summary>
/// Access to the usbipd-win command line. All methods are asynchronous, time-limited and cancellable;
/// failures are reported as <see cref="UsbipdException"/>, cancellation as <see cref="OperationCanceledException"/>.
/// Mutating calls (attach, detach, bind, unbind) are serialized.
/// </summary>
public interface IUsbipdClient
{
    /// <summary>Reads all devices via <c>usbipd state</c>.</summary>
    Task<IReadOnlyList<UsbDevice>> GetStateAsync(CancellationToken cancellationToken);

    /// <summary>Reads the version via <c>usbipd --version</c>.</summary>
    Task<Version> GetVersionAsync(CancellationToken cancellationToken);

    /// <summary>Attaches the device to WSL (<c>usbipd attach --busid &lt;id&gt; --wsl</c>). The device must be bound.</summary>
    Task AttachAsync(string busId, CancellationToken cancellationToken);

    /// <summary>Detaches the device and waits until <c>usbipd state</c> no longer reports it as attached.</summary>
    Task DetachAsync(string busId, CancellationToken cancellationToken);

    /// <summary>Binds ("shares") the device. Runs elevated (one UAC prompt).</summary>
    Task BindAsync(string busId, bool force, CancellationToken cancellationToken);

    /// <summary>Unbinds the device (detaching it first if attached). Runs elevated (one UAC prompt).</summary>
    Task UnbindAsync(string busId, CancellationToken cancellationToken);

    /// <summary>
    /// Unbinds a shared device by its registry GUID, which also works while it is not connected (it then has no
    /// bus ID). Runs elevated (one UAC prompt).
    /// </summary>
    Task UnbindByGuidAsync(Guid persistedGuid, CancellationToken cancellationToken);

    /// <summary>
    /// Like <see cref="UnbindByGuidAsync"/> for several devices, with as few UAC prompts as possible (normally one).
    /// Not every single failure is reported: read the state afterwards.
    /// </summary>
    Task UnbindByGuidsAsync(IReadOnlyList<Guid> persistedGuids, CancellationToken cancellationToken);
}
