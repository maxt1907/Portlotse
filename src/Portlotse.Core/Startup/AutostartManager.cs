using System.Security;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Settings;

namespace Portlotse.Core.Startup;

/// <summary>"Start with Windows". The entry in Windows is the only record of whether it is enabled.</summary>
public sealed partial class AutostartManager
{
    private readonly IAutostartService _autostart;
    private readonly SettingsService _settings;
    private readonly string _executable;
    private readonly ILogger<AutostartManager> _logger;

    /// <param name="autostart">Access to the entry.</param>
    /// <param name="settings">Settings.</param>
    /// <param name="executable">Full path of the running app.</param>
    /// <param name="logger">Logger.</param>
    public AutostartManager(IAutostartService autostart, SettingsService settings, string executable, ILogger<AutostartManager>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executable);
        _autostart = autostart ?? throw new ArgumentNullException(nameof(autostart));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _executable = executable;
        _logger = logger ?? NullLogger<AutostartManager>.Instance;
    }

    private string Command => $"\"{_executable}\"{(_settings.Current.StartMinimized ? " --minimized" : string.Empty)}";

    /// <summary>Whether the app starts with Windows. An unreadable entry counts as "no".</summary>
    public bool IsEnabled
    {
        get
        {
            try
            {
                return _autostart.GetCommand() is not null;
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                LogFailed(ex);
                return false;
            }
        }
    }

    /// <summary>Adds or removes the entry.</summary>
    /// <returns>The error message, or <c>null</c> on success.</returns>
    public string? SetEnabled(bool isEnabled) => Try(() =>
    {
        if (isEnabled)
        {
            _autostart.SetCommand(Command);
        }
        else
        {
            _autostart.Remove();
        }

        LogChanged(isEnabled);
    });

    /// <summary>
    /// Updates an existing entry that differs from what it should be: the app was moved or updated, or
    /// <see cref="AppSettings.StartMinimized"/> changed.
    /// </summary>
    /// <returns>The error message, or <c>null</c> on success.</returns>
    public string? Repair() => Try(() =>
    {
        if (_autostart.GetCommand() is { } existing && existing != Command)
        {
            _autostart.SetCommand(Command);
            LogRepaired(existing, Command);
        }
    });

    private string? Try(Action action)
    {
        try
        {
            action();
            return null;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            LogFailed(ex);
            return ex.Message;
        }
    }

    private static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or SecurityException;

    [LoggerMessage(Level = LogLevel.Information, Message = "Start with Windows: {IsEnabled}")]
    private partial void LogChanged(bool isEnabled);

    [LoggerMessage(Level = LogLevel.Information, Message = "Autostart entry updated from {Old} to {New}")]
    private partial void LogRepaired(string old, string @new);

    [LoggerMessage(Level = LogLevel.Error, Message = "Accessing the autostart entry failed")]
    private partial void LogFailed(Exception exception);
}
