using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Portlotse.App.Services;
using Portlotse.Core.Devices;
using Portlotse.Core.Usbipd;

namespace Portlotse.App.ViewModels;

/// <summary>One row of the device list. Updated in place when the device changes.</summary>
public sealed partial class DeviceItemViewModel : ObservableObject
{
    private readonly DevicesViewModel _owner;
    private readonly ILocalizer _localizer;

    public DeviceItemViewModel(UsbDevice device, DevicesViewModel owner, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(device);
        _owner = owner;
        _localizer = localizer;
        InstanceId = device.InstanceId;
        Update(device);
    }

    /// <summary>Stable identity (key of the diff).</summary>
    public string InstanceId { get; }

    [ObservableProperty]
    public partial UsbDevice Device { get; private set; } = null!;

    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Details { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StateText { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AttachButtonName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DetachButtonName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string CancelButtonName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string MoreButtonName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string RemoveButtonName { get; private set; } = string.Empty;

    /// <summary>Shown for saved devices only.</summary>
    [ObservableProperty]
    public partial string LastSeenText { get; private set; } = string.Empty;

    public DeviceActions Actions => DeviceActions.For(Device);

    public bool IsAttachedBadge => Device.State == UsbDeviceState.Attached;

    public bool IsSharedBadge => Device.State == UsbDeviceState.Shared;

    public bool IsNeutralBadge => !IsAttachedBadge && !IsSharedBadge;

    /// <summary>Cancellation of the running action, or <c>null</c> if the device is idle. Set by the owner.</summary>
    internal CancellationTokenSource? Operation
    {
        get;
        set
        {
            field = value;
            NotifyActionState();
        }
    }

    public bool IsBusy => Operation is not null;

    public bool IsIdle => !IsBusy;

    public bool ShowAttachButton => IsIdle && Actions.CanAttach;

    public bool ShowDetachButton => IsIdle && Actions.CanDetach;

    public bool CanCancel => Operation is { IsCancellationRequested: false };

    public void Update(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        Device = device;
        Name = _owner.NameOf(device);
        StateText = _localizer.Describe(device.State);

        var parts = new List<string>(4);
        if (device.Vendor is { } vendor)
        {
            parts.Add(vendor);
        }

        if (device.VidPid is { } vidPid)
        {
            parts.Add(vidPid.ToString());
        }

        if (device.HasUsableBusId)
        {
            parts.Add(_localizer.Format("Device_BusId", device.BusId));
        }

        if (device.ComPorts is { } ports)
        {
            parts.Add(ports);
        }

        Details = string.Join(" · ", parts);
        AttachButtonName = _localizer.Format("Device_AttachName", Name);
        DetachButtonName = _localizer.Format("Device_DetachName", Name);
        CancelButtonName = _localizer.Format("Device_CancelName", Name);
        MoreButtonName = _localizer.Format("Device_MoreName", Name);
        RemoveButtonName = _localizer.Format("Device_RemoveName", Name);

        OnPropertyChanged(nameof(IsAttachedBadge));
        OnPropertyChanged(nameof(IsSharedBadge));
        OnPropertyChanged(nameof(IsNeutralBadge));
        NotifyActionState();
    }

    public void SetLastSeen(DateTimeOffset? time) => LastSeenText = time is { } value
        ? _localizer.Format("Device_LastSeen", value.ToLocalTime().ToString("g", CultureInfo.CurrentCulture))
        : _localizer.GetString("Device_NeverSeen");

    /// <summary>Screen readers use this as the name of the list item.</summary>
    public override string ToString() => $"{Name}, {StateText}";

    /// <summary>The badge is dropped on narrow windows.</summary>
    public bool ShowStateBadge => !_owner.IsNarrow;

    internal void NotifyLayoutChanged() => OnPropertyChanged(nameof(ShowStateBadge));

    [RelayCommand]
    private async Task AttachAsync()
    {
        if (await _owner.IsInputDeviceOrHubAsync(Device)
            && !await _owner.Dialogs.ConfirmAsync("Confirm_InputDeviceTitle", "Confirm_InputDeviceMessage", "Confirm_Attach", Name))
        {
            return;
        }

        await _owner.RunActionAsync(this, (actions, ct) => actions.AttachAsync(InstanceId, ct));
    }

    [RelayCommand]
    private async Task ForceShareAsync()
    {
        if (await _owner.Dialogs.ConfirmAsync("Confirm_ForceShareTitle", "Confirm_ForceShareMessage", "Confirm_ForceShare", Name))
        {
            await _owner.RunActionAsync(this, (actions, ct) => actions.ForceShareAsync(InstanceId, ct));
        }
    }

    [RelayCommand]
    private Task DetachAsync() => _owner.RunActionAsync(this, (actions, ct) => actions.DetachAsync(InstanceId, unbind: false, ct));

    [RelayCommand]
    private Task DetachAndUnbindAsync() => _owner.RunActionAsync(this, (actions, ct) => actions.DetachAsync(InstanceId, unbind: true, ct));

    [RelayCommand]
    private Task BindAsync() => _owner.RunActionAsync(this, (actions, ct) => actions.BindAsync(InstanceId, ct));

    [RelayCommand]
    private Task UnbindAsync() => _owner.RunActionAsync(this, (actions, ct) => actions.UnbindAsync(InstanceId, ct));

    /// <summary>Edits the rule if the device already has one.</summary>
    [RelayCommand]
    private Task CreateRuleAsync() => _owner.Rules.CreateAsync(Device);

    [RelayCommand]
    private Task RenameAsync() => _owner.Rules.RenameAsync(Device);

    [RelayCommand]
    private void CopyInstanceId() => _owner.CopyToClipboard(InstanceId);

    [RelayCommand]
    private void Cancel()
    {
        Operation?.Cancel();
        OnPropertyChanged(nameof(CanCancel));
    }

    private void NotifyActionState()
    {
        OnPropertyChanged(nameof(IsBusy));
        OnPropertyChanged(nameof(IsIdle));
        OnPropertyChanged(nameof(ShowAttachButton));
        OnPropertyChanged(nameof(ShowDetachButton));
        OnPropertyChanged(nameof(CanCancel));
    }
}
