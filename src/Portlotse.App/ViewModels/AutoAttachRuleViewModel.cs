using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Portlotse.App.Services;
using Portlotse.Core.AutoAttach;

namespace Portlotse.App.ViewModels;

/// <summary>One row of the rule list. Updated in place.</summary>
public sealed partial class AutoAttachRuleViewModel : ObservableObject
{
    private readonly AutoAttachService _autoAttach;
    private readonly RuleEditor _editor;
    private readonly ILocalizer _localizer;
    private AutoAttachRule _rule;
    private bool _isUpdating;

    public AutoAttachRuleViewModel(AutoAttachRule rule, AutoAttachService autoAttach, RuleEditor editor, ILocalizer localizer)
    {
        _rule = rule;
        _autoAttach = autoAttach;
        _editor = editor;
        _localizer = localizer;
    }

    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string Details { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string StatusText { get; private set; } = string.Empty;

    /// <summary>The rule needs the user.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoProblem))]
    public partial bool HasProblem { get; private set; }

    public bool HasNoProblem => !HasProblem;

    [ObservableProperty]
    public partial bool ShowRetry { get; private set; }

    [ObservableProperty]
    public partial bool ShowAllow { get; private set; }

    [ObservableProperty]
    public partial bool IsEnabled { get; set; }

    [ObservableProperty]
    public partial string EnabledName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string RetryName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string AllowName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string EditName { get; private set; } = string.Empty;

    [ObservableProperty]
    public partial string DeleteName { get; private set; } = string.Empty;

    public void Update(AutoAttachRule rule, string name, string? vendor, AutoAttachState state, bool isPaused)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(state);
        _rule = rule;
        _isUpdating = true;
        IsEnabled = rule.Enabled;
        _isUpdating = false;

        Name = name;
        var identity = _localizer.DescribeIdentity(rule);
        Details = vendor is null ? identity : $"{vendor} · {identity}";
        StatusText = _localizer.Describe(state, isPaused);
        HasProblem = state.Status is AutoAttachStatus.Paused or AutoAttachStatus.NeedsConfirmation or AutoAttachStatus.IncompatibleHub;
        ShowRetry = state.Status == AutoAttachStatus.Paused;
        ShowAllow = state.Status == AutoAttachStatus.NeedsConfirmation;
        EnabledName = _localizer.Format("Rule_EnabledName", name);
        RetryName = _localizer.Format("Rule_RetryName", name);
        AllowName = _localizer.Format("Rule_AllowName", name);
        EditName = _localizer.Format("Rule_EditName", name);
        DeleteName = _localizer.Format("Rule_DeleteName", name);
    }

    /// <summary>Screen readers use this as the name of the list item.</summary>
    public override string ToString() => $"{Name}, {StatusText}";

    partial void OnIsEnabledChanged(bool value)
    {
        if (!_isUpdating)
        {
            _editor.SetEnabled(_rule.Id, value);
        }
    }

    [RelayCommand]
    private void Retry() => _autoAttach.Retry(_rule.Id);

    [RelayCommand]
    private Task AllowAsync() => _editor.AllowInputDeviceAsync(_rule);

    [RelayCommand]
    private Task EditAsync() => _editor.EditAsync(_rule);

    [RelayCommand]
    private void Delete() => _editor.Delete(_rule.Id);
}
