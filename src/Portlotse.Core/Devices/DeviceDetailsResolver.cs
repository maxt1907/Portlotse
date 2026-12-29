using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Adds what usbipd does not report: <see cref="UsbDevice.ReportedName"/> and <see cref="UsbDevice.Vendor"/>. Not
/// thread-safe; <see cref="DeviceStateService"/> calls it for one snapshot after the other.
/// </summary>
public sealed partial class DeviceDetailsResolver
{
    /// <summary>
    /// A slower lookup does not delay the device list: the device is shown with the name from usbipd, and the reported
    /// name follows with a later snapshot.
    /// </summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private readonly IReportedNameProvider _provider;
    private readonly UsbVendors _vendors;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<DeviceDetailsResolver> _logger;
    private readonly Dictionary<string, Entry> _entries = new(DeviceDiff.KeyComparer);

    public DeviceDetailsResolver(
        IReportedNameProvider provider, UsbVendors vendors, TimeProvider timeProvider, ILogger<DeviceDetailsResolver>? logger = null)
    {
        _provider = provider ?? throw new ArgumentNullException(nameof(provider));
        _vendors = vendors ?? throw new ArgumentNullException(nameof(vendors));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? NullLogger<DeviceDetailsResolver>.Instance;
    }

    /// <summary>Returns the devices with their details. Throws only <see cref="OperationCanceledException"/>.</summary>
    public async Task<IReadOnlyList<UsbDevice>> AddDetailsAsync(IReadOnlyList<UsbDevice> devices, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(devices);
        var vendors = await _vendors.GetAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
        await UpdateNamesAsync(devices, cancellationToken).ConfigureAwait(false);
        return devices
            .Select(d => d with
            {
                ReportedName = _entries[d.InstanceId].Name,
                Vendor = d.VidPid is { } id ? vendors.GetValueOrDefault(id.Vid) : null,
            })
            .ToList();
    }

    /// <summary>
    /// Asks once per device, and again when Windows gets it back: it was plugged in (maybe with a new firmware) or
    /// detached from WSL.
    /// </summary>
    private async Task UpdateNamesAsync(IReadOnlyList<UsbDevice> devices, CancellationToken cancellationToken)
    {
        var listed = devices.Select(d => d.InstanceId).ToHashSet(DeviceDiff.KeyComparer);
        foreach (var id in _entries.Keys.Where(id => !listed.Contains(id)).ToList())
        {
            _entries.Remove(id);
        }

        var started = new List<Task>();
        foreach (var device in devices)
        {
            var isInWindows = device is { IsConnected: true, IsAttached: false };
            var isNew = !_entries.TryGetValue(device.InstanceId, out var entry);
            if (entry is null)
            {
                _entries.Add(device.InstanceId, entry = new Entry());
            }

            if ((isNew || (isInWindows && !entry.IsInWindows)) && entry.Lookup is null)
            {
                started.Add(entry.Lookup = LookUpAsync(device.InstanceId));
            }

            entry.IsInWindows = isInWindows;
        }

        if (started.Count > 0)
        {
            try
            {
                await Task.WhenAll(started).WaitAsync(Timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
            }
            catch (TimeoutException)
            {
                LogTimeout();
            }
        }

        foreach (var entry in _entries.Values.Where(e => e.Lookup is { IsCompleted: true }))
        {
            // While a device is attached to WSL or unplugged, Windows may not know the name any more.
            entry.Name = await entry.Lookup!.ConfigureAwait(false) ?? entry.Name;
            entry.Lookup = null;
        }
    }

    /// <summary>Never throws. Not canceled with the snapshot, because a later one uses the result.</summary>
    private async Task<string?> LookUpAsync(string instanceId)
    {
        try
        {
            var name = Clean(await _provider.GetAsync(instanceId, CancellationToken.None).ConfigureAwait(false));
            LogName(instanceId, name);
            return name;
        }
        catch (Exception ex)
        {
            LogLookupFailed(ex, instanceId);
            return null;
        }
    }

    /// <summary>
    /// The name comes from the firmware of the device: removes control and formatting characters and superfluous spaces.
    /// Returns <c>null</c> if nothing is left.
    /// </summary>
    internal static string? Clean(string? name)
    {
        var result = new StringBuilder();
        foreach (var c in name ?? string.Empty)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                if (result.Length > 0 && result[^1] != ' ')
                {
                    result.Append(' ');
                }
            }
            else if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format)
            {
                result.Append(c);
            }
        }

        var text = result.ToString().TrimEnd();
        return text.Length > 0 ? text : null;
    }

    private sealed class Entry
    {
        public string? Name { get; set; }

        /// <summary>Connected and not attached to WSL in the previous snapshot.</summary>
        public bool IsInWindows { get; set; }

        /// <summary>The running lookup.</summary>
        public Task<string?>? Lookup { get; set; }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Name reported by {InstanceId}: {Name}")]
    private partial void LogName(string instanceId, string? name);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking up the reported names takes longer than expected")]
    private partial void LogTimeout();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Looking up the name reported by {InstanceId} failed")]
    private partial void LogLookupFailed(Exception exception, string instanceId);
}
