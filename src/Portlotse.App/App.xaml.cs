using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Portlotse.App.Services;
using Portlotse.App.ViewModels;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;
using Portlotse.Windows.Shell;

namespace Portlotse.App;

/// <summary>Owns the process: one instance, tray icon and background monitors, with or without a visible window.</summary>
public partial class App : Application, IAppLifetime
{
    /// <summary>How long <c>--exit</c> waits for the running app.</summary>
    private static readonly TimeSpan ExitTimeout = TimeSpan.FromSeconds(10);

    private readonly CommandLineOptions _options;
    private readonly IHost _host;
    private readonly ILogger<App> _logger;
    private readonly SettingsService _settings;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private MainWindow? _window;
    private TrayService? _tray;
    private bool _isExiting;

    public App()
    {
        _options = CommandLineOptions.Parse(Environment.GetCommandLineArgs().Skip(1).ToArray());
        _host = AppHost.Build(_options, this);
        _logger = _host.Services.GetRequiredService<ILogger<App>>();
        _settings = _host.Services.GetRequiredService<SettingsService>();
        UnhandledException += OnUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;

        // Before the first resource is loaded.
        _host.Services.GetRequiredService<AppLanguageService>().Apply();
        InitializeComponent();
    }

    /// <summary>Service provider for pages, which XAML creates without DI.</summary>
    public static IServiceProvider Services => ((App)Current)._host.Services;

    /// <inheritdoc />
    public string Restart()
    {
        _window?.SavePlacement();
        _settings.Flush();

        // The process ends without further notice; the icon would stay until the mouse touches it.
        _tray?.Hide();
        var reason = AppInstance.Restart(CommandLineOptions.RestartArguments(Environment.GetCommandLineArgs().Skip(1)));
        _logger.LogRestartFailed(reason);
        _tray?.Show();
        return reason.ToString();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            // The app ends on its own terms: it also runs without a window (--minimized).
            DispatcherShutdownMode = DispatcherShutdownMode.OnExplicitShutdown;
            LogStart();
            if (_options.Exit)
            {
                await ExitRunningInstanceAsync();
                Shutdown();
                return;
            }

            if (_options.CaptureFolder is { } captureFolder)
            {
                await CaptureAsync(captureFolder);
                Shutdown();
                return;
            }

            if (await RedirectToRunningInstanceAsync())
            {
                Shutdown();
                return;
            }

            _tray = _host.Services.GetRequiredService<TrayService>();
            _tray.OpenRequested += (_, _) => ShowWindow();
            _tray.ExitRequested += (_, _) => Shutdown();
            _tray.Show();

            var notifications = _host.Services.GetRequiredService<NotificationService>();
            notifications.Clicked += (_, _) => ShowAutoAttach();
            notifications.Start();

            // After an update, the entry may still point to the old folder.
            _host.Services.GetRequiredService<AutostartManager>().Repair();
            _host.Services.GetRequiredService<BackgroundMonitors>().Start();
            if (!_options.Minimized)
            {
                ShowWindow();
                CheckForUpdates();
            }
        }
        catch (Exception ex)
        {
            // Without a window, the process would otherwise keep running unnoticed.
            _logger.LogUnhandled(ex);
            Environment.ExitCode = 1;
            Exit();
        }
    }

    /// <summary>A second start shows the window of the running app. The demo counts as an app of its own.</summary>
    private async Task<bool> RedirectToRunningInstanceAsync()
    {
        var instance = FindInstance();
        if (instance.IsCurrent)
        {
            instance.Activated += OnRedirected;
            return false;
        }

        var processId = instance.ProcessId;
        _logger.LogRedirecting(processId);
        if (!_options.Minimized)
        {
            NativeWindow.AllowForeground(processId);
            await instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs());
        }

        return true;
    }

    private AppInstance FindInstance() => AppInstance.FindOrRegisterForKey(_options.Demo ? "Portlotse.Demo" : "Portlotse");

    /// <summary>Portlotse was started again. Raised on a background thread.</summary>
    private void OnRedirected(object? sender, AppActivationArguments args)
    {
        // Belongs to the other process, which may end soon: read it now.
        var isExitRequest = CommandLineOptions.IsExitRequest((args.Data as global::Windows.ApplicationModel.Activation.ILaunchActivatedEventArgs)?.Arguments);
        _dispatcher.TryEnqueue(() =>
        {
            if (isExitRequest)
            {
                Shutdown();
            }
            else
            {
                ShowWindow();
            }
        });
    }

    /// <summary>Asks the running app to end and waits for it. The exit code is 1 if it is still running.</summary>
    private async Task ExitRunningInstanceAsync()
    {
        var instance = FindInstance();
        if (instance.IsCurrent)
        {
            return;
        }

        _logger.LogRedirecting(instance.ProcessId);
        try
        {
            using var process = Process.GetProcessById((int)instance.ProcessId);
            using var timeout = new CancellationTokenSource(ExitTimeout);
            await instance.RedirectActivationToAsync(AppInstance.GetCurrent().GetActivatedEventArgs()).AsTask(timeout.Token);
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (ArgumentException)
        {
            // It has just ended.
        }
        catch (OperationCanceledException)
        {
            _logger.LogExitTimedOut();
            Environment.ExitCode = 1;
        }
    }

    /// <summary>Renders the screenshots, without tray icon and notifications. A failure ends the app with exit code 1.</summary>
    private async Task CaptureAsync(string folder)
    {
        var screenshots = _host.Services.GetRequiredService<ScreenshotService>();
        if (_options.CaptureLanguage is null)
        {
            await screenshots.CaptureAllLanguagesAsync(folder);
            return;
        }

        _host.Services.GetRequiredService<BackgroundMonitors>().Start();
        ShowWindow();
        await screenshots.CaptureAsync(_window!, folder);
    }

    /// <summary>The window is created when it is first needed, then only hidden and shown.</summary>
    private void ShowWindow()
    {
        if (_isExiting)
        {
            return;
        }

        if (_window is null)
        {
            _window = _host.Services.GetRequiredService<MainWindow>();
            _window.AppWindow.Closing += OnWindowClosing;
            _window.Closed += OnWindowClosed;
        }

        _window.BringToFront();
    }

    /// <summary>Only when the app starts with a window, and only once it is there: the check must not delay it.</summary>
    private void CheckForUpdates()
    {
        if (_window?.Root is not { } root)
        {
            return;
        }

        if (root.IsLoaded)
        {
            Check();
        }
        else
        {
            root.Loaded += OnLoaded;
        }

        void OnLoaded(object sender, RoutedEventArgs args)
        {
            root.Loaded -= OnLoaded;
            Check();
        }

        void Check() => _ = _host.Services.GetRequiredService<UpdateViewModel>().CheckOnStartupAsync();
    }

    /// <summary>The user clicked a notification.</summary>
    private void ShowAutoAttach()
    {
        ShowWindow();
        _window?.ShowAutoAttach();
    }

    /// <summary>The user closes the window.</summary>
    private void OnWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        // Without an icon, there would be no way back to the app.
        if (!_isExiting && _settings.Current.MinimizeToTray && _tray?.IsVisible == true)
        {
            args.Cancel = true;
            _window?.HideToTray();
        }
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        _window = null;
        if (!_isExiting)
        {
            // Not while the window is still closing.
            _isExiting = true;
            _dispatcher.TryEnqueue(Stop);
        }
    }

    private void Shutdown()
    {
        if (!_isExiting)
        {
            _isExiting = true;
            Stop();
        }
    }

    private void Stop()
    {
        _window?.Close();
        _logger.LogStoppingMessage();
        _host.Dispose();
        Exit();
    }

    private void LogStart()
    {
        var version = _host.Services.GetRequiredService<AppInfo>().Version;
        _logger.LogStartedMessage(version, _options.Demo);
        foreach (var error in _options.Errors)
        {
            _logger.LogArgumentErrorMessage(error);
        }

        if (_options.Unknown.Count > 0)
        {
            _logger.LogUnknownArgumentsMessage(string.Join(' ', _options.Unknown));
        }
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        _logger.LogUnhandled(e.Exception);
    }

    private void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        _logger.LogUnobserved(e.Exception);
        e.SetObserved();
    }
}

internal static partial class AppLog
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Portlotse {Version} started (demo {Demo})")]
    public static partial void LogStartedMessage(this ILogger logger, string version, bool demo);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Command line: {Error}")]
    public static partial void LogArgumentErrorMessage(this ILogger logger, string error);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Ignoring unknown arguments: {Arguments}")]
    public static partial void LogUnknownArgumentsMessage(this ILogger logger, string arguments);

    [LoggerMessage(Level = LogLevel.Information, Message = "Already running (pid {ProcessId})")]
    public static partial void LogRedirecting(this ILogger logger, uint processId);

    [LoggerMessage(Level = LogLevel.Error, Message = "The running app did not end")]
    public static partial void LogExitTimedOut(this ILogger logger);

    [LoggerMessage(Level = LogLevel.Error, Message = "Restarting failed: {Reason}")]
    public static partial void LogRestartFailed(this ILogger logger, global::Windows.ApplicationModel.Core.AppRestartFailureReason reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Portlotse stopping")]
    public static partial void LogStoppingMessage(this ILogger logger);

    [LoggerMessage(Level = LogLevel.Critical, Message = "Unhandled exception")]
    public static partial void LogUnhandled(this ILogger logger, Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Unobserved task exception")]
    public static partial void LogUnobserved(this ILogger logger, Exception exception);
}
