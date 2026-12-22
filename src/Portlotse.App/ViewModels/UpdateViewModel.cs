using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.Services;
using Portlotse.Core.Settings;
using Portlotse.Core.Updates;

namespace Portlotse.App.ViewModels;

/// <summary>
/// Updates of Portlotse: the check at the start, the section on the settings page, and the bar above the pages that shows
/// the progress of an update. Used on the UI thread only.
/// </summary>
public sealed partial class UpdateViewModel : ObservableObject, IDisposable
{
    private readonly UpdateChecker _checker;
    private readonly UpdateInstaller _installer;
    private readonly SettingsService _settings;
    private readonly DialogService _dialogs;
    private readonly AppInfo _appInfo;
    private readonly ILocalizer _localizer;
    private readonly ILogger<UpdateViewModel> _logger;
    private readonly CancellationTokenSource _shutdown = new();

    /// <summary>The update that "Check now" has found.</summary>
    private AppRelease? _found;

    /// <summary>The update that is being installed or has failed.</summary>
    private AppRelease? _release;
    private CancellationTokenSource? _download;

    public UpdateViewModel(
        UpdateChecker checker,
        UpdateInstaller installer,
        SettingsService settings,
        DialogService dialogs,
        AppInfo appInfo,
        ILocalizer localizer,
        ILogger<UpdateViewModel> logger)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _checker = checker;
        _installer = installer;
        _settings = settings;
        _dialogs = dialogs;
        _appInfo = appInfo;
        _localizer = localizer;
        _logger = logger;
        CheckOnStartup = settings.Current.CheckForUpdates;
    }

    /// <summary>The setting "Check for updates on startup".</summary>
    [ObservableProperty]
    public partial bool CheckOnStartup { get; set; }

    /// <summary>"Check now" has a result: success, information (new version) or warning (failed).</summary>
    [ObservableProperty]
    public partial bool IsCheckResultOpen { get; private set; }

    [ObservableProperty]
    public partial InfoBarSeverity CheckSeverity { get; private set; }

    [ObservableProperty]
    public partial string CheckTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CheckMessage { get; private set; } = string.Empty;

    /// <summary>The result is a new version, which can be installed from there.</summary>
    [ObservableProperty]
    public partial bool HasFoundUpdate { get; private set; }

    [ObservableProperty]
    public partial bool IsBarOpen { get; set; }

    [ObservableProperty]
    public partial InfoBarSeverity BarSeverity { get; private set; }

    [ObservableProperty]
    public partial string BarTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string BarMessage { get; private set; } = string.Empty;

    /// <summary>"Cancel" during the download, "Open release page" after a failure.</summary>
    [ObservableProperty]
    public partial string BarActionText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBarActionVisible { get; private set; }

    /// <summary>The bar can only be closed after a failure.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsBarClosable))]
    public partial bool IsUpdating { get; private set; }

    public bool IsBarClosable => !IsUpdating;

    /// <summary>Percentage of the download.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    [ObservableProperty]
    public partial bool IsProgressIndeterminate { get; private set; }

    /// <summary>The automatic check. Shows a dialog if there is a new version, otherwise nothing, not even errors.</summary>
    public async Task CheckOnStartupAsync()
    {
        try
        {
            await Task.Run(_installer.DeleteDownloads);
            if (await _checker.CheckOnStartupAsync(_shutdown.Token) is { } release)
            {
                await OfferAsync(release);
            }
        }
        catch (OperationCanceledException)
        {
            // The app ends.
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    partial void OnCheckOnStartupChanged(bool value) => _settings.Update(s => s with { CheckForUpdates = value });

    [RelayCommand]
    private async Task CheckNowAsync()
    {
        try
        {
            // Closed in between, so screen readers read the result again even if it is the same.
            IsCheckResultOpen = false;
            var result = await _checker.CheckAsync(_shutdown.Token);
            _found = result.Update;
            HasFoundUpdate = _found is not null;
            if (result.Error is { } error)
            {
                ShowCheckResult(InfoBarSeverity.Warning, _localizer.GetString("Update_CheckFailed"), error);
            }
            else if (_found is not null)
            {
                ShowCheckResult(
                    InfoBarSeverity.Informational,
                    _localizer.Format("Update_Available", _found.Version),
                    _localizer.GetString(_installer.CanInstall(_found) ? "Update_InstallHint" : "Update_PortableHint"));
            }
            else
            {
                ShowCheckResult(
                    InfoBarSeverity.Success,
                    _localizer.GetString("Update_UpToDate"),
                    _localizer.Format("Update_CurrentVersion", _appInfo.Version));
            }
        }
        catch (OperationCanceledException)
        {
            // The app ends.
        }
        catch (Exception ex)
        {
            LogFailed(ex);
            ShowCheckResult(InfoBarSeverity.Warning, _localizer.GetString("Update_CheckFailed"), ex.Message);
        }
    }

    /// <summary>"Update now" on the settings page.</summary>
    [RelayCommand]
    private async Task UpdateFoundAsync()
    {
        try
        {
            if (_found is { } release)
            {
                await AcceptAsync(release);
            }
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    /// <summary>"What's new" on the settings page.</summary>
    [RelayCommand]
    private Task ShowNewsAsync() => _found is { } release ? OpenPageAsync(release) : Task.CompletedTask;

    [RelayCommand]
    private async Task BarActionAsync()
    {
        try
        {
            if (IsUpdating)
            {
                _download?.Cancel();
            }
            else if (_release is { } release)
            {
                await OpenPageAsync(release);
            }
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    private async Task OfferAsync(AppRelease release)
    {
        var answer = await _dialogs.OfferUpdateAsync(
            release.Version.ToString(), _appInfo.Version, _installer.CanInstall(release), () => _ = OpenPageAsync(release));
        if (answer.TurnOff)
        {
            CheckOnStartup = false;
        }

        if (answer.IsAccepted)
        {
            await AcceptAsync(release);
        }
    }

    /// <summary>Installs the update, or opens its page if this copy cannot be updated.</summary>
    private Task AcceptAsync(AppRelease release) => _installer.CanInstall(release) ? UpdateAsync(release) : OpenPageAsync(release);

    /// <summary>Downloads and starts the installer, which ends this process. Returns only if that failed.</summary>
    private async Task UpdateAsync(AppRelease release)
    {
        if (IsUpdating || release.Setup is not { } setup)
        {
            return;
        }

        _release = release;
        using var download = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _download = download;
        IsUpdating = true;
        Progress = 0;
        IsProgressIndeterminate = true;
        ShowBar(
            InfoBarSeverity.Informational,
            _localizer.Format("Update_Downloading", release.Version),
            string.Empty,
            _localizer.GetString("Confirm_Cancel"));
        try
        {
            var path = await _installer.DownloadAsync(setup, new Progress<int>(ShowProgress), download.Token);

            // From here on, the installer is in charge.
            _download = null;
            IsProgressIndeterminate = true;
            ShowBar(
                InfoBarSeverity.Informational,
                _localizer.Format("Update_Installing", release.Version),
                _localizer.GetString("Update_InstallingMessage"),
                action: null);
            await _installer.InstallAsync(path);
        }
        catch (OperationCanceledException)
        {
            IsBarOpen = false;
        }
        catch (Exception ex)
        {
            LogFailed(ex);
            ShowFailure(ex is UpdateException update
                ? _localizer.Format("UpdateError_" + update.Kind, ex.Message)
                : ex.Message);
        }
        finally
        {
            _download = null;
            IsUpdating = false;
        }
    }

    /// <summary>Reports can still arrive after the download has ended.</summary>
    private void ShowProgress(int percent)
    {
        if (_download is not null)
        {
            IsProgressIndeterminate = false;
            Progress = percent;
        }
    }

    /// <summary>Opens the release notes in the browser.</summary>
    private async Task OpenPageAsync(AppRelease release)
    {
        try
        {
            if (await global::Windows.System.Launcher.LaunchUriAsync(release.Page))
            {
                return;
            }

            LogOpenFailed(release.Page);
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }

        // The address, so the user can open it.
        _release = release;
        ShowFailure(release.Page.ToString());
    }

    private void ShowFailure(string message) => ShowBar(
        InfoBarSeverity.Error, _localizer.GetString("Update_FailedTitle"), message, _localizer.GetString("Update_OpenPage"));

    private void ShowCheckResult(InfoBarSeverity severity, string title, string message)
    {
        CheckSeverity = severity;
        CheckTitle = title;
        CheckMessage = message;
        IsCheckResultOpen = true;
    }

    private void ShowBar(InfoBarSeverity severity, string title, string message, string? action)
    {
        BarSeverity = severity;
        BarTitle = title;
        BarMessage = message;
        BarActionText = action ?? string.Empty;
        IsBarActionVisible = action is not null;
        IsBarOpen = true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Updating Portlotse failed")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Windows could not open {Page}")]
    private partial void LogOpenFailed(Uri page);
}
