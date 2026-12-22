using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Storage;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Remembers when each device was last seen connected, because <c>usbipd state</c> has no timestamps (SOURCE.md).
/// Fed with every snapshot by <see cref="DeviceStateService"/>. Thread-safe; file errors are logged, never thrown.
/// </summary>
public sealed partial class LastSeenStore : IDisposable
{
    /// <summary>While nothing is plugged or unplugged, the file is only updated this often.</summary>
    internal static readonly TimeSpan SaveInterval = TimeSpan.FromMinutes(10);

    /// <summary>Devices usbipd no longer lists are forgotten after this time.</summary>
    internal static readonly TimeSpan Retention = TimeSpan.FromDays(365);

    private readonly string? _path;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<LastSeenStore> _logger;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, DateTimeOffset> _lastSeen = new(DeviceDiff.KeyComparer);
    private HashSet<string> _connected = new(DeviceDiff.KeyComparer);
    private DateTimeOffset _lastSave = DateTimeOffset.MinValue;
    private bool _loaded;

    /// <param name="path">JSON file, or <c>null</c> to keep everything in memory (demo mode).</param>
    /// <param name="timeProvider">Clock.</param>
    /// <param name="logger">Logger.</param>
    public LastSeenStore(string? path, TimeProvider timeProvider, ILogger<LastSeenStore>? logger = null)
    {
        _path = path;
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? NullLogger<LastSeenStore>.Instance;
    }

    /// <summary>When the device was last seen connected, or <c>null</c> if never.</summary>
    public DateTimeOffset? Get(string instanceId)
    {
        lock (_lock)
        {
            EnsureLoaded();
            return _lastSeen.TryGetValue(instanceId, out var time) ? time : null;
        }
    }

    /// <summary>Overrides the time of a device in memory (demo mode).</summary>
    public void Set(string instanceId, DateTimeOffset time)
    {
        lock (_lock)
        {
            EnsureLoaded();
            _lastSeen[instanceId] = time;
        }
    }

    /// <summary>Records the devices connected in <paramref name="snapshot"/>, and those that just disappeared.</summary>
    public void Observe(IReadOnlyCollection<UsbDevice> snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        lock (_lock)
        {
            EnsureLoaded();
            var now = _timeProvider.GetUtcNow();
            var connected = snapshot.Where(d => d.IsConnected).Select(d => d.InstanceId).ToHashSet(DeviceDiff.KeyComparer);

            // Includes devices unplugged since the previous snapshot, which may be old if polling was paused.
            Touch(_connected, now);
            Touch(connected, now);

            var changed = !connected.SetEquals(_connected);
            _connected = connected;
            if (changed || now - _lastSave >= SaveInterval)
            {
                var listed = snapshot.Select(d => d.InstanceId).ToHashSet(DeviceDiff.KeyComparer);
                foreach (var id in _lastSeen.Where(e => now - e.Value > Retention && !listed.Contains(e.Key)).Select(e => e.Key).ToList())
                {
                    _lastSeen.Remove(id);
                }

                Save(now);
            }
        }
    }

    /// <summary>Saves the final times: whatever is connected now was seen until now.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            if (_connected.Count > 0)
            {
                var now = _timeProvider.GetUtcNow();
                Touch(_connected, now);
                Save(now);
            }
        }
    }

    private void Touch(IEnumerable<string> instanceIds, DateTimeOffset time)
    {
        foreach (var id in instanceIds)
        {
            _lastSeen[id] = time;
        }
    }

    private void EnsureLoaded()
    {
        if (_loaded)
        {
            return;
        }

        _loaded = true;
        if (_path is null)
        {
            return;
        }

        try
        {
            if (!File.Exists(_path))
            {
                return;
            }

            var file = JsonSerializer.Deserialize(File.ReadAllText(_path), LastSeenJsonContext.Default.LastSeenFile);
            foreach (var (id, time) in file?.LastSeen ?? [])
            {
                _lastSeen[id] = time;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            LogLoadFailed(ex, _path);
        }
    }

    private void Save(DateTimeOffset now)
    {
        // Also after a failure, so a read-only folder is not retried on every poll.
        _lastSave = now;
        if (_path is null)
        {
            return;
        }

        try
        {
            var file = new LastSeenFile { LastSeen = new Dictionary<string, DateTimeOffset>(_lastSeen) };
            AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(file, LastSeenJsonContext.Default.LastSeenFile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex, _path);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot read {Path}; starting without last-seen times")]
    private partial void LogLoadFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot write {Path}")]
    private partial void LogSaveFailed(Exception exception, string path);
}

internal sealed class LastSeenFile
{
    public int SchemaVersion { get; set; } = 1;

    /// <summary>Instance ID → UTC time.</summary>
    public Dictionary<string, DateTimeOffset>? LastSeen { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(LastSeenFile))]
internal sealed partial class LastSeenJsonContext : JsonSerializerContext
{
}
