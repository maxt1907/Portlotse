using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Portlotse.Core.Logging;

/// <summary>
/// Minimal file logger: one file per day (<c>portlotse-yyyyMMdd.log</c>) in a folder, old files are deleted
/// after <see cref="FileLoggerOptions.RetainedFileCount"/> days. Writes are synchronous, short and serialized;
/// a failing disk never throws into the caller.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private readonly ConcurrentDictionary<string, FileLogger> _loggers = new(StringComparer.Ordinal);
    private readonly FileLoggerOptions _options;
    private readonly TimeProvider _timeProvider;
    private readonly Lock _lock = new();
    private StreamWriter? _writer;
    private string? _currentPath;
    private bool _disposed;

    public FileLoggerProvider(FileLoggerOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.Directory);
        _options = options;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Path of the file written to today.</summary>
    public string CurrentFilePath => Path.Combine(_options.Directory, FileName(_timeProvider.GetLocalNow()));

    /// <inheritdoc />
    public ILogger CreateLogger(string categoryName) =>
        _loggers.GetOrAdd(categoryName, name => new FileLogger(this, name));

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            CloseWriter();
        }
    }

    internal static string FileName(DateTimeOffset date) =>
        string.Create(CultureInfo.InvariantCulture, $"portlotse-{date:yyyyMMdd}.log");

    internal bool IsEnabled(LogLevel level) => level != LogLevel.None && level >= _options.MinimumLevel;

    internal void Write(string category, LogLevel level, EventId eventId, string message, Exception? exception)
    {
        var now = _timeProvider.GetLocalNow();
        var line = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append(" [").Append(LevelName(level)).Append("] ")
            .Append(category);
        if (eventId.Id != 0)
        {
            line.Append('[').Append(eventId.Id.ToString(CultureInfo.InvariantCulture)).Append(']');
        }

        line.Append(": ").Append(message);
        if (exception is not null)
        {
            line.AppendLine().Append(exception);
        }

        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            try
            {
                var writer = GetWriter(now);

                // A second start writes to the same file. .NET only looks for the end when it opens the file.
                writer.BaseStream.Seek(0, SeekOrigin.End);
                writer.WriteLine(line.ToString());
                writer.Flush();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Logging must never break the app; retry with a fresh writer next time.
                CloseWriter();
            }
        }
    }

    private StreamWriter GetWriter(DateTimeOffset now)
    {
        var path = Path.Combine(_options.Directory, FileName(now));
        if (_writer is not null && string.Equals(path, _currentPath, StringComparison.Ordinal))
        {
            return _writer;
        }

        CloseWriter();
        Directory.CreateDirectory(_options.Directory);
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        _writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        _currentPath = path;
        DeleteOldFiles();
        return _writer;
    }

    private void CloseWriter()
    {
        try
        {
            _writer?.Dispose();
        }
        catch (IOException)
        {
            // Nothing more to do.
        }

        _writer = null;
        _currentPath = null;
    }

    private void DeleteOldFiles()
    {
        try
        {
            var files = Directory.GetFiles(_options.Directory, "portlotse-*.log")
                .OrderByDescending(f => Path.GetFileName(f), StringComparer.Ordinal)
                .Skip(Math.Max(1, _options.RetainedFileCount));
            foreach (var file in files)
            {
                File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Best effort.
        }
    }

    private static string LevelName(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRC",
        LogLevel.Debug => "DBG",
        LogLevel.Information => "INF",
        LogLevel.Warning => "WRN",
        LogLevel.Error => "ERR",
        LogLevel.Critical => "CRT",
        _ => "???",
    };

    private sealed class FileLogger(FileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => provider.IsEnabled(logLevel);

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            if (!IsEnabled(logLevel))
            {
                return;
            }

            provider.Write(category, logLevel, eventId, formatter(state, exception), exception);
        }
    }
}

/// <summary>Configuration of <see cref="FileLoggerProvider"/>.</summary>
public sealed class FileLoggerOptions
{
    /// <summary>Folder for the log files (created on demand).</summary>
    public required string Directory { get; init; }

    public LogLevel MinimumLevel { get; init; } = LogLevel.Information;

    /// <summary>Number of daily files to keep, including today's.</summary>
    public int RetainedFileCount { get; init; } = 7;
}
