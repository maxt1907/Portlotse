using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Storage;

namespace Portlotse.Core.Settings;

/// <summary>
/// Loads the settings once and saves changes in the background. Thread-safe. File errors never throw: they are logged
/// and reported by <see cref="SaveFailed"/>.
/// </summary>
public sealed partial class SettingsService : IDisposable
{
    private readonly string? _path;
    private readonly ILogger<SettingsService> _logger;
    private readonly Lock _lock = new();
    private readonly Lock _fileLock = new();
    private readonly bool _isReadOnly;
    private AppSettings _current;
    private AppSettings _saved;

    public SettingsService(string path, ILogger<SettingsService>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _logger = logger ?? NullLogger<SettingsService>.Instance;
        _current = _saved = Load(path, out _isReadOnly);
    }

    /// <summary>Settings that are never written to disk (screenshots).</summary>
    public SettingsService(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _logger = NullLogger<SettingsService>.Instance;
        _current = _saved = settings.Normalize();
    }

    /// <summary>Raised on the thread that changed the settings.</summary>
    public event EventHandler? Changed;

    /// <summary>Raised on a background thread when the settings could not be written.</summary>
    public event EventHandler? SaveFailed;

    public AppSettings Current => Volatile.Read(ref _current);

    /// <summary>Applies a change and saves it in the background.</summary>
    public void Update(Func<AppSettings, AppSettings> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        lock (_lock)
        {
            var updated = change(_current).Normalize();
            if (updated == _current)
            {
                return;
            }

            Volatile.Write(ref _current, updated);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        _ = Task.Run(Flush);
    }

    /// <summary>Writes the latest settings now, unless they are already on disk.</summary>
    public void Flush()
    {
        if (_path is null)
        {
            return;
        }

        var failed = false;
        lock (_fileLock)
        {
            var settings = Current;
            if (settings == _saved)
            {
                return;
            }

            // Also after a failure: the next change tries again.
            _saved = settings;
            try
            {
                if (_isReadOnly)
                {
                    throw new IOException("The existing settings could not be read and are not overwritten.");
                }

                AtomicFile.WriteAllText(_path, JsonSerializer.Serialize(settings, SettingsJsonContext.Default.AppSettings));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogSaveFailed(ex, _path);
                failed = true;
            }
        }

        if (failed)
        {
            SaveFailed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <inheritdoc />
    public void Dispose() => Flush();

    private AppSettings Load(string path, out bool isReadOnly)
    {
        isReadOnly = false;
        try
        {
            if (File.Exists(path))
            {
                var settings = JsonSerializer.Deserialize(File.ReadAllText(path), SettingsJsonContext.Default.AppSettings);
                return (settings ?? new AppSettings()).Normalize();
            }
        }
        catch (JsonException ex)
        {
            LogInvalid(ex, path);
            KeepInvalidFile(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogLoadFailed(ex, path);
            isReadOnly = true;
        }

        return new AppSettings();
    }

    private void KeepInvalidFile(string path)
    {
        try
        {
            File.Move(path, path + ".bad", overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            LogSaveFailed(ex, path + ".bad");
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "{Path} is not valid; using the default settings (the file is kept as .bad)")]
    private partial void LogInvalid(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot read {Path}; using the default settings without saving changes")]
    private partial void LogLoadFailed(Exception exception, string path);

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot write {Path}")]
    private partial void LogSaveFailed(Exception exception, string path);
}
