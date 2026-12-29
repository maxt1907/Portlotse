using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Dispatching;
using Portlotse.App.Services;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;
using Portlotse.Core.Wsl;
using Windows.ApplicationModel.DataTransfer;

namespace Portlotse.App.ViewModels;

/// <summary>
/// Device list and device actions. The collections are updated by diff (rows are kept, so selection and scroll
/// position survive). Must be created on the UI thread.
/// </summary>
public sealed partial class DevicesViewModel : ObservableObject, IDisposable
{
    private readonly DeviceStateService _deviceState;
    private readonly DeviceMonitor _monitor;
    private readonly DeviceActionService _actions;
    private readonly LastSeenStore _lastSeen;
    private readonly InputDeviceDetector _inputDevices;
    private readonly DeviceAliases _aliases;
    private readonly SettingsService _settings;
    private readonly WslStatusMonitor _wsl;
    private readonly IWslStarter _wslStarter;
    private readonly PrerequisiteMonitor _prerequisites;
    private readonly UsbipdServiceStarter _serviceStarter;
    private readonly ILocalizer _localizer;
    private readonly ILogger<DevicesViewModel> _logger;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly CancellationTokenSource _shutdown = new();

    /// <summary>One row per device, whichever group it is in.</summary>
    private readonly Dictionary<string, DeviceItemViewModel> _items = new(DeviceDiff.KeyComparer);
    private CancellationTokenSource? _removeOperation;
    private bool _showAllSaved;
    private bool _wasSearching;
    private bool _wasSavedExpanded;
    private bool _isReadError;
    private bool _hasRead;
    private bool _wasReady;

    public DevicesViewModel(
        DeviceStateService deviceState,
        DeviceMonitor monitor,
        DeviceActionService actions,
        LastSeenStore lastSeen,
        InputDeviceDetector inputDevices,
        DeviceAliases aliases,
        SettingsService settings,
        DialogService dialogs,
        RuleEditor rules,
        WslStatusMonitor wsl,
        IWslStarter wslStarter,
        PrerequisiteMonitor prerequisites,
        UsbipdServiceStarter serviceStarter,
        ILocalizer localizer,
        ILogger<DevicesViewModel> logger)
    {
        _deviceState = deviceState;
        _monitor = monitor;
        _actions = actions;
        _lastSeen = lastSeen;
        _inputDevices = inputDevices;
        _aliases = aliases;
        _settings = settings;
        Dialogs = dialogs;
        Rules = rules;
        _wsl = wsl;
        _wslStarter = wslStarter;
        _prerequisites = prerequisites;
        _serviceStarter = serviceStarter;
        _wasReady = prerequisites.IsReady;
        _localizer = localizer;
        _logger = logger;
        _deviceState.DevicesChanged += OnDevicesChanged;
        _settings.Changed += OnSettingsChanged;
        _monitor.LastErrorChanged += OnLastErrorChanged;
        _wsl.StatusChanged += OnWslStatusChanged;
        _prerequisites.PropertyChanged += OnPrerequisitesChanged;
        UpdateWslStatus();
        ShowReadState();
        Sync();
    }

    /// <summary>
    /// Filter of <see cref="Devices"/> and <see cref="SavedDevices"/>. <see cref="AttachedDevices"/> always shows
    /// everything that is attached.
    /// </summary>
    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    private bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);

    /// <summary>Devices are plugged in, but the search finds none of them.</summary>
    [ObservableProperty]
    public partial bool HasNoMatch { get; private set; }

    /// <summary>The devices that are plugged in.</summary>
    public ObservableCollection<DeviceItemViewModel> Devices { get; } = [];

    /// <summary>The devices attached to WSL (the same rows as in <see cref="Devices"/>).</summary>
    public ObservableCollection<DeviceItemViewModel> AttachedDevices { get; } = [];

    /// <summary>
    /// Shared devices that are not plugged in, most recently seen first; limited to
    /// <see cref="DeviceGroups.SavedLimit"/> until the user asks for all or searches.
    /// </summary>
    public ObservableCollection<DeviceItemViewModel> SavedDevices { get; } = [];

    [ObservableProperty]
    public partial bool HasSaved { get; private set; }

    /// <summary>Expanded while searching, so the matches are visible.</summary>
    [ObservableProperty]
    public partial bool IsSavedExpanded { get; set; }

    [ObservableProperty]
    public partial string SavedHeader { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMoreSaved { get; private set; }

    [ObservableProperty]
    public partial string ShowAllSavedText { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanRemoveAllSaved))]
    public partial bool IsRemovingSaved { get; private set; }

    /// <summary>Not while searching: it removes all shares, not only those shown.</summary>
    public bool CanRemoveAllSaved => !IsRemovingSaved && !IsSearching;

    /// <summary>Whether attaching is possible right now ("Waiting for WSL").</summary>
    [ObservableProperty]
    public partial string WslStatusText { get; private set; } = string.Empty;

    /// <summary>No WSL 2 distribution is running, but one could be started.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartWsl))]
    public partial bool CanStartWsl { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStartWsl))]
    public partial bool IsStartingWsl { get; private set; }

    public bool ShowStartWsl => CanStartWsl && !IsStartingWsl;

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    [ObservableProperty]
    public partial bool HasNothingAttached { get; private set; } = true;

    [ObservableProperty]
    public partial string ErrorTitle { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string? ErrorMessage { get; private set; }

    [ObservableProperty]
    public partial bool IsErrorOpen { get; set; }

    /// <summary>The error can be fixed by starting the usbipd service.</summary>
    [ObservableProperty]
    public partial bool ShowStartService { get; private set; }

    /// <summary>The device list is too narrow for the state badges.</summary>
    public bool IsNarrow
    {
        get;
        set
        {
            if (field == value)
            {
                return;
            }

            field = value;
            foreach (var item in _items.Values)
            {
                item.NotifyLayoutChanged();
            }
        }
    }

    internal DialogService Dialogs { get; }

    internal RuleEditor Rules { get; }

    public bool HasRule(UsbDevice device) => Rules.Find(device) is not null;

    /// <summary>The user's name for the device, or its original one.</summary>
    internal string NameOf(UsbDevice device) => _aliases.NameOf(device);

    /// <summary>If the check fails, the user is asked to be on the safe side.</summary>
    internal async Task<bool> IsInputDeviceOrHubAsync(UsbDevice device)
    {
        try
        {
            return await _inputDevices.IsInputDeviceOrHubAsync(device, _shutdown.Token);
        }
        catch (Exception ex)
        {
            LogClassificationFailed(ex, device.InstanceId);
            return true;
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _deviceState.DevicesChanged -= OnDevicesChanged;
        _settings.Changed -= OnSettingsChanged;
        _monitor.LastErrorChanged -= OnLastErrorChanged;
        _wsl.StatusChanged -= OnWslStatusChanged;
        _prerequisites.PropertyChanged -= OnPrerequisitesChanged;
        _shutdown.Cancel();
        _shutdown.Dispose();
    }

    /// <summary>
    /// Runs an action on one device: the row shows progress and can be canceled, then the list is re-read.
    /// Never throws; failures are shown in the InfoBar.
    /// </summary>
    internal async Task RunActionAsync(DeviceItemViewModel item, Func<DeviceActionService, CancellationToken, Task> action)
    {
        if (item.IsBusy || _shutdown.IsCancellationRequested)
        {
            return;
        }

        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        item.Operation = operation;
        ActionError? error;
        try
        {
            error = await ExecuteAsync(action, operation.Token);
        }
        finally
        {
            item.Operation = null;
        }

        if (error is not null)
        {
            ShowActionError(_localizer.Format("Devices_ActionFailedTitle", item.Name), error);
        }
    }

    /// <summary>Runs an action and re-reads the list. Never throws; returns the error or <c>null</c>.</summary>
    private async Task<ActionError?> ExecuteAsync(Func<DeviceActionService, CancellationToken, Task> action, CancellationToken cancellationToken)
    {
        IsErrorOpen = false;
        ActionError? error = null;
        try
        {
            await action(_actions, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Canceled by the user or on shutdown.
        }
        catch (UsbipdException ex)
        {
            error = new ActionError(_localizer.Describe(ex.Error), ex.Kind == UsbipdErrorKind.ServiceNotRunning);
        }
        catch (Exception ex)
        {
            LogActionFailed(ex);
            error = new ActionError(ex.Message, IsServiceStopped: false);
        }

        if (_shutdown.IsCancellationRequested)
        {
            return null;
        }

        try
        {
            // Also after a failure or cancellation: the device may have changed anyway.
            await _monitor.RefreshAsync(_shutdown.Token);
            Sync();
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        if (error is null)
        {
            ShowReadState();
        }

        return error;
    }

    [RelayCommand]
    private async Task RemoveAllSavedAsync()
    {
        // All of them, not just the ones shown.
        var ids = _deviceState.Devices.Where(d => !d.IsConnected).Select(d => d.InstanceId).ToList();
        if (ids.Count == 0
            || IsRemovingSaved
            || !await Dialogs.ConfirmAsync("Confirm_RemoveAllTitle", "Confirm_RemoveAllMessage", "Confirm_RemoveAll", ids.Count.ToString(CultureInfo.CurrentCulture))
            || _shutdown.IsCancellationRequested)
        {
            return;
        }

        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
        _removeOperation = operation;
        IsRemovingSaved = true;
        ActionError? error;
        try
        {
            error = await ExecuteAsync((actions, ct) => actions.UnbindSavedAsync(ids, ct), operation.Token);
        }
        finally
        {
            _removeOperation = null;
            IsRemovingSaved = false;
        }

        if (error is not null)
        {
            ShowActionError(_localizer.GetString("Devices_RemoveFailedTitle"), error);
        }
    }

    private void ShowActionError(string title, ActionError error)
    {
        ShowError(title, error.Message, isReadError: false, error.IsServiceStopped);
        if (error.IsServiceStopped)
        {
            // Normally switches to the setup page right away.
            _ = _prerequisites.CheckAsync();
        }
    }

    /// <summary>Button in the error bar.</summary>
    [RelayCommand]
    private async Task StartServiceAsync(CancellationToken cancellationToken)
    {
        string? error;
        try
        {
            error = await _serviceStarter.StartAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex)
        {
            LogActionFailed(ex);
            error = ex.Message;
        }

        if (error is null)
        {
            IsErrorOpen = false;
        }
        else
        {
            ShowError(_localizer.GetString("Devices_StartServiceFailedTitle"), error, isReadError: false, offerStartService: true);
        }

        await _prerequisites.CheckAsync();
    }

    /// <summary>Starts the default distribution. The generated cancel command stops waiting and ends it again.</summary>
    [RelayCommand(IncludeCancelCommand = true)]
    private async Task StartWslAsync(CancellationToken cancellationToken)
    {
        IsStartingWsl = true;
        try
        {
            await _wslStarter.StartAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Canceled by the user.
        }
        catch (Exception ex)
        {
            LogStartWslFailed(ex);
            ShowError(_localizer.GetString("Devices_StartWslFailedTitle"), Describe(ex), isReadError: false);
        }

        try
        {
            // Not only at the next poll.
            await _wsl.RefreshAsync(_shutdown.Token);
            UpdateWslStatus();
        }
        catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException)
        {
            // The app ends.
        }
        finally
        {
            IsStartingWsl = false;
        }
    }

    private void OnPrerequisitesChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PrerequisiteMonitor.IsReady))
        {
            return;
        }

        // The service was started on the setup page or elsewhere: its error is obsolete.
        var isReady = _prerequisites.IsReady;
        if (isReady && !_wasReady && ShowStartService)
        {
            IsErrorOpen = false;
        }

        _wasReady = isReady;
    }

    [RelayCommand]
    private void CancelRemoveAllSaved() => _removeOperation?.Cancel();

    partial void OnSearchTextChanged(string value)
    {
        if (_wasSearching != IsSearching)
        {
            _wasSearching = IsSearching;
            if (IsSearching)
            {
                _wasSavedExpanded = IsSavedExpanded;
            }

            IsSavedExpanded = IsSearching || _wasSavedExpanded;
            OnPropertyChanged(nameof(CanRemoveAllSaved));
        }

        Sync();
    }

    [RelayCommand]
    private void ShowAllSaved()
    {
        _showAllSaved = true;
        Sync();
    }

    internal void CopyToClipboard(string text)
    {
        try
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
        catch (Exception ex)
        {
            // The clipboard can be locked by another process.
            LogCopyFailed(ex);
            ShowError(_localizer.GetString("Devices_CopyFailedTitle"), ex.Message, isReadError: false);
        }
    }

    [RelayCommand]
    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        _wsl.Request();
        try
        {
            await _monitor.RefreshAsync(cancellationToken);
            _hasRead |= _monitor.LastError is null;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        ShowReadState();
        Sync();
    }

    /// <summary>Shows or closes the error about reading the list. A failed action stays visible.</summary>
    private void ShowReadState()
    {
        if (_monitor.LastError is { } error)
        {
            ShowError(_localizer.GetString("Devices_ReadFailedTitle"), Describe(error), isReadError: true);
        }
        else if (_isReadError)
        {
            IsErrorOpen = false;
        }
    }

    private void OnLastErrorChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(ShowReadState);

    private void OnWslStatusChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(UpdateWslStatus);

    private void UpdateWslStatus()
    {
        CanStartWsl = _wsl.Status is { CanStart: true };
        WslStatusText = Describe(_wsl.Status);
    }

    private string Describe(WslStatus? status) => status switch
    {
        null => string.Empty,
        { IsInstalled: false } => _localizer.GetString("Wsl_NotAvailable"),
        { RunningDistributions: [var single] } => _localizer.Format("Wsl_Running", single),
        { IsDistributionRunning: true } => _localizer.Format("Wsl_RunningSeveral", string.Join(", ", status.RunningDistributions)),
        { IsDistributionInstalled: false } => _localizer.GetString("Wsl_NoDistribution"),
        _ => _localizer.GetString("Wsl_Waiting"),
    };

    private string Describe(Exception ex) => ex is UsbipdException usbipd ? _localizer.Describe(usbipd.Error) : ex.Message;

    private void OnDevicesChanged(object? sender, DeviceChangeSet changes)
    {
        // Raised on a background thread; Sync reads the latest snapshot, so the order of calls does not matter.
        _dispatcher.TryEnqueue(Sync);
    }

    /// <summary>A device may have a new name.</summary>
    private void OnSettingsChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(Sync);

    /// <summary>Brings the collections in line with the current snapshot without rebuilding them.</summary>
    private void Sync()
    {
        var snapshot = _deviceState.Devices;
        var present = snapshot.Select(d => d.InstanceId).ToHashSet(DeviceDiff.KeyComparer);
        foreach (var id in _items.Keys.Where(id => !present.Contains(id)).ToList())
        {
            _items.Remove(id);
        }

        foreach (var device in snapshot)
        {
            if (!_items.TryGetValue(device.InstanceId, out var item))
            {
                _items.Add(device.InstanceId, new DeviceItemViewModel(device, this, _localizer));
            }
            else if (item.Device != device || item.Name != NameOf(device))
            {
                // Updating an unchanged row would only make screen readers and bindings work for nothing.
                item.Update(device);
            }
        }

        var groups = DeviceGroups.Create(snapshot, _lastSeen.Get);
        foreach (var saved in groups.Saved)
        {
            _items[saved.Device.InstanceId].SetLastSeen(saved.LastSeen);
        }

        var savedMatches = groups.Saved.Where(s => IsMatch(s.Device)).ToList();
        var shown = _showAllSaved || IsSearching ? savedMatches : savedMatches.Take(DeviceGroups.SavedLimit);
        CollectionSync.Apply(Devices, Rows(groups.Connected.Where(IsMatch)));
        CollectionSync.Apply(AttachedDevices, Rows(groups.Attached));
        CollectionSync.Apply(SavedDevices, Rows(shown.Select(s => s.Device)));

        IsEmpty = _hasRead && groups.Connected.Count == 0;
        HasNoMatch = groups.Connected.Count > 0 && Devices.Count == 0;
        HasNothingAttached = AttachedDevices.Count == 0;
        HasSaved = savedMatches.Count > 0;
        SavedHeader = _localizer.Format("Devices_SavedHeader", savedMatches.Count);
        HasMoreSaved = SavedDevices.Count < savedMatches.Count;
        ShowAllSavedText = _localizer.Format("Devices_ShowAllSaved", savedMatches.Count);
    }

    private bool IsMatch(UsbDevice device) => DeviceSearch.Matches(SearchText, device, _aliases.Get(device.InstanceId));

    private List<DeviceItemViewModel> Rows(IEnumerable<UsbDevice> devices) => devices.Select(d => _items[d.InstanceId]).ToList();

    private sealed record ActionError(string Message, bool IsServiceStopped);

    private void ShowError(string title, string message, bool isReadError, bool offerStartService = false)
    {
        ShowStartService = offerStartService;
        _isReadError = isReadError;
        ErrorTitle = title;
        ErrorMessage = message;
        IsErrorOpen = true;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Determining the kind of {InstanceId} failed")]
    private partial void LogClassificationFailed(Exception exception, string instanceId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Starting WSL failed")]
    private partial void LogStartWslFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Error, Message = "Device action failed")]
    private partial void LogActionFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Copying to the clipboard failed")]
    private partial void LogCopyFailed(Exception exception);
}
