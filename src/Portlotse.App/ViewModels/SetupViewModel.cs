using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Portlotse.App.Services;
using Portlotse.Core.Prerequisites;

namespace Portlotse.App.ViewModels;

/// <summary>Setup page shown instead of the device list while a prerequisite is missing.</summary>
public sealed partial class SetupViewModel : ObservableObject
{
    private readonly PrerequisiteMonitor _monitor;
    private readonly IWingetInstaller _winget;
    private readonly UsbipdServiceStarter _serviceStarter;
    private readonly ILocalizer _localizer;
    private readonly ILogger<SetupViewModel> _logger;
    private bool _actionRunning;

    public SetupViewModel(
        PrerequisiteMonitor monitor,
        IWingetInstaller winget,
        UsbipdServiceStarter serviceStarter,
        ILocalizer localizer,
        ILogger<SetupViewModel> logger)
    {
        _monitor = monitor;
        _winget = winget;
        _serviceStarter = serviceStarter;
        _localizer = localizer;
        _logger = logger;
        _monitor.PropertyChanged += OnMonitorChanged;
        Update();
    }

    public Uri UsbipdReleasesUri { get; } = AppInfo.UsbipdReleasesUri;

    public Uri WslInstallDocsUri { get; } = AppInfo.WslInstallDocsUri;

    [ObservableProperty]
    public partial string Title { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Description { get; private set; } = string.Empty;

    /// <summary>The check is running and no result is shown yet.</summary>
    [ObservableProperty]
    public partial bool ShowProgress { get; private set; }

    /// <summary>A result (or failure) is shown.</summary>
    [ObservableProperty]
    public partial bool ShowResult { get; private set; }

    [ObservableProperty]
    public partial bool ShowWingetButton { get; private set; }

    [ObservableProperty]
    public partial string WingetButtonText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowNoWingetHint { get; private set; }

    [ObservableProperty]
    public partial bool ShowReleasesLink { get; private set; }

    [ObservableProperty]
    public partial bool ShowStartServiceButton { get; private set; }

    [ObservableProperty]
    public partial bool ShowWslDocsLink { get; private set; }

    /// <summary>An action or a check is running: buttons are disabled.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    public bool IsIdle => !IsBusy;

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    [RelayCommand]
    private async Task CheckAgainAsync()
    {
        IsErrorOpen = false;
        await _monitor.CheckAsync();
    }

    [RelayCommand]
    private async Task InstallWithWingetAsync(CancellationToken cancellationToken)
    {
        await RunActionAsync(async () =>
        {
            var upgrade = _monitor.Report?.Status == PrerequisiteStatus.UsbipdOutdated;
            var result = await _winget.InstallUsbipdAsync(upgrade, cancellationToken);
            if (!result.Succeeded)
            {
                ShowError(result switch
                {
                    { StartFailed: true } => _localizer.GetString("Setup_WingetStartFailed"),
                    { TimedOut: true } => _localizer.GetString("Setup_WingetTimedOut"),
                    _ => _localizer.Format("Setup_WingetFailed", "0x" + result.ExitCode.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)),
                });
            }
        });
    }

    [RelayCommand]
    private async Task StartServiceAsync(CancellationToken cancellationToken)
    {
        await RunActionAsync(async () =>
        {
            if (await _serviceStarter.StartAsync(cancellationToken) is { } message)
            {
                ShowError(message);
            }
        });
    }

    /// <summary>Runs an action, then re-checks. Exceptions are logged and shown, never thrown.</summary>
    private async Task RunActionAsync(Func<Task> action)
    {
        IsErrorOpen = false;
        _actionRunning = true;
        UpdateBusy();
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
            // Canceled by the user or on shutdown.
        }
        catch (Exception ex)
        {
            LogActionFailed(ex);
            ShowError(_localizer.Format("Setup_UnexpectedError", ex.Message));
        }
        finally
        {
            _actionRunning = false;
            UpdateBusy();
        }

        await _monitor.CheckAsync();
    }

    private void ShowError(string message)
    {
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    private void OnMonitorChanged(object? sender, PropertyChangedEventArgs e) => Update();

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(IsIdle));
    }

    private void Update()
    {
        var report = _monitor.Report;
        var status = report?.Status;
        ShowProgress = _monitor.IsChecking && report is null;
        ShowResult = !ShowProgress;
        UpdateBusy();

        var usbipdProblem = status is PrerequisiteStatus.UsbipdMissing or PrerequisiteStatus.UsbipdOutdated;
        ShowWingetButton = usbipdProblem && report!.WingetAvailable;
        ShowNoWingetHint = usbipdProblem && !report!.WingetAvailable;
        ShowReleasesLink = usbipdProblem;
        WingetButtonText = _localizer.GetString(status == PrerequisiteStatus.UsbipdOutdated ? "Setup_UpdateButton" : "Setup_InstallButton");
        ShowStartServiceButton = status == PrerequisiteStatus.ServiceStopped;
        ShowWslDocsLink = status == PrerequisiteStatus.WslMissing;

        var minimum = PrerequisiteReport.MinimumUsbipdVersion.ToString(2);
        (Title, Description) = status switch
        {
            null when ShowProgress => (_localizer.GetString("Setup_Checking"), string.Empty),
            null => (_localizer.GetString("Setup_CheckFailed_Title"),
                _localizer.Format("Setup_CheckFailed_Description", _monitor.LastError ?? string.Empty)),
            PrerequisiteStatus.UsbipdMissing => (_localizer.GetString("Setup_UsbipdMissing_Title"),
                _localizer.Format("Setup_UsbipdMissing_Description", minimum)),
            PrerequisiteStatus.UsbipdOutdated => (_localizer.GetString("Setup_UsbipdOutdated_Title"),
                _localizer.Format(
                    "Setup_UsbipdOutdated_Description",
                    report!.UsbipdVersion?.ToString(3) ?? _localizer.GetString("Setup_VersionUnknown"),
                    minimum)),
            PrerequisiteStatus.ServiceStopped => (_localizer.GetString("Setup_ServiceStopped_Title"),
                _localizer.GetString("Setup_ServiceStopped_Description")),
            PrerequisiteStatus.WslMissing => (_localizer.GetString("Setup_WslMissing_Title"),
                _localizer.GetString("Setup_WslMissing_Description")),
            _ => (string.Empty, string.Empty),
        };
    }

    private void UpdateBusy() => IsBusy = _monitor.IsChecking || _actionRunning;

    [LoggerMessage(Level = LogLevel.Error, Message = "Setup action failed")]
    private partial void LogActionFailed(Exception exception);
}
