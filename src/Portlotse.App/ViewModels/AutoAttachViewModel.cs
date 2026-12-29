using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Dispatching;
using Portlotse.App.Services;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;

namespace Portlotse.App.ViewModels;

/// <summary>A device a rule can be created for.</summary>
public sealed record RuleCandidate(UsbDevice Device, string Name);

/// <summary>Auto-attach page: the rules and what they are doing. Must be created on the UI thread.</summary>
public sealed partial class AutoAttachViewModel : ObservableObject, IDisposable
{
    private readonly SettingsService _settings;
    private readonly AutoAttachService _autoAttach;
    private readonly DeviceStateService _devices;
    private readonly DeviceAliases _aliases;
    private readonly RuleEditor _editor;
    private readonly ILocalizer _localizer;
    private readonly DispatcherQueue _dispatcher = DispatcherQueue.GetForCurrentThread();
    private readonly Dictionary<Guid, AutoAttachRuleViewModel> _items = [];

    public AutoAttachViewModel(
        SettingsService settings,
        AutoAttachService autoAttach,
        DeviceStateService devices,
        DeviceAliases aliases,
        RuleEditor editor,
        ILocalizer localizer)
    {
        _settings = settings;
        _autoAttach = autoAttach;
        _devices = devices;
        _aliases = aliases;
        _editor = editor;
        _localizer = localizer;
        _settings.Changed += OnChanged;
        _autoAttach.StateChanged += OnChanged;
        _devices.DevicesChanged += OnDevicesChanged;
        Sync();
    }

    public ObservableCollection<AutoAttachRuleViewModel> Rules { get; } = [];

    [ObservableProperty]
    public partial bool IsEmpty { get; private set; }

    /// <summary>The switch for all rules, the opposite of "Pause auto-attach" in the tray menu.</summary>
    [ObservableProperty]
    public partial bool IsOn { get; set; }

    /// <summary>Known devices without a rule, connected ones first.</summary>
    public IReadOnlyList<RuleCandidate> GetCandidates() =>
        _devices.Devices
            .Where(d => AutoAttachRule.CanCreateFor(d) && _editor.Find(d) is null)
            .OrderByDescending(d => d.IsConnected)
            .Select(d => new RuleCandidate(d, _aliases.NameOf(d)))
            .ToList();

    public Task CreateRuleAsync(UsbDevice device) => _editor.CreateAsync(device);

    /// <inheritdoc />
    public void Dispose()
    {
        _settings.Changed -= OnChanged;
        _autoAttach.StateChanged -= OnChanged;
        _devices.DevicesChanged -= OnDevicesChanged;
    }

    partial void OnIsOnChanged(bool value) => _settings.Update(s => s with { AutoAttachPaused = !value });

    private void OnChanged(object? sender, EventArgs e) => _dispatcher.TryEnqueue(Sync);

    private void OnDevicesChanged(object? sender, DeviceChangeSet e) => _dispatcher.TryEnqueue(Sync);

    private void Sync()
    {
        var settings = _settings.Current;
        var rules = settings.AutoAttachRules;
        IsOn = !settings.AutoAttachPaused;
        foreach (var id in _items.Keys.Except(rules.Select(r => r.Id)).ToList())
        {
            _items.Remove(id);
        }

        var rows = new List<AutoAttachRuleViewModel>(rules.Count);
        foreach (var rule in rules)
        {
            if (!_items.TryGetValue(rule.Id, out var item))
            {
                _items.Add(rule.Id, item = new AutoAttachRuleViewModel(rule, _autoAttach, _editor, _localizer));
            }

            var device = _devices.Devices.FirstOrDefault(rule.Matches);
            item.Update(rule, _aliases.NameOf(rule, device), device?.Vendor, _autoAttach.GetState(rule.Id), settings.AutoAttachPaused);
            rows.Add(item);
        }

        CollectionSync.Apply(Rules, rows);
        IsEmpty = Rules.Count == 0;
    }
}
