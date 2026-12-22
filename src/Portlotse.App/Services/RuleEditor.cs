using Microsoft.Extensions.Logging;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;
using Portlotse.Core.Settings;
using Portlotse.Core.Usbipd;

namespace Portlotse.App.Services;

/// <summary>
/// Creates, edits and deletes auto-attach rules and renames devices, for both the device list and the Auto-attach page.
/// Never throws. Used on the UI thread only.
/// </summary>
public sealed partial class RuleEditor
{
    private readonly SettingsService _settings;
    private readonly DeviceStateService _devices;
    private readonly DeviceAliases _aliases;
    private readonly InputDeviceDetector _inputDevices;
    private readonly DialogService _dialogs;
    private readonly ILogger<RuleEditor> _logger;

    public RuleEditor(
        SettingsService settings,
        DeviceStateService devices,
        DeviceAliases aliases,
        InputDeviceDetector inputDevices,
        DialogService dialogs,
        ILogger<RuleEditor> logger)
    {
        _settings = settings;
        _devices = devices;
        _aliases = aliases;
        _inputDevices = inputDevices;
        _dialogs = dialogs;
        _logger = logger;
    }

    public AutoAttachRule? Find(UsbDevice device) => _settings.Current.AutoAttachRules.FirstOrDefault(r => r.Matches(device));

    /// <summary>Creates a rule for the device, or edits the one it already has.</summary>
    public async Task CreateAsync(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        try
        {
            if (Find(device) is { } existing)
            {
                await EditAsync(existing);
                return;
            }

            // Confirmed once here; the rule then attaches the device without asking.
            var isInputDevice = await _inputDevices.IsInputDeviceOrHubAsync(device, CancellationToken.None);
            if (isInputDevice && !await ConfirmInputDeviceAsync(_aliases.NameOf(device)))
            {
                return;
            }

            var rule = AutoAttachRule.CreateFor(device) with { AllowInputDevice = isInputDevice };
            if (await _dialogs.EditRuleAsync(rule, isNew: true, _aliases.Get(device.InstanceId), device.DisplayName) is not { } name)
            {
                return;
            }

            // The name first: the rule may attach the device, and announce it, right away.
            _aliases.Set(device.InstanceId, name);
            _settings.Update(s => s.AutoAttachRules.Any(r => r.Matches(device)) ? s : s with { AutoAttachRules = [.. s.AutoAttachRules, rule] });
            LogCreated(rule.Id, device.InstanceId, rule.MatchType);
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    public async Task EditAsync(AutoAttachRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        try
        {
            var device = _devices.Devices.FirstOrDefault(rule.Matches);
            var instanceId = device?.InstanceId ?? rule.InstanceId;
            var originalName = device?.DisplayName ?? rule.DeviceName ?? rule.VidPid;
            if (await _dialogs.EditRuleAsync(rule, isNew: false, _aliases.Get(instanceId), originalName) is { } name && instanceId is not null)
            {
                _aliases.Set(instanceId, name);
            }
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    public async Task RenameAsync(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        try
        {
            if (await _dialogs.RenameAsync(_aliases.Get(device.InstanceId), device.DisplayName) is { } name)
            {
                _aliases.Set(device.InstanceId, name);
            }
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    /// <summary>Asks for the confirmation a rule is missing.</summary>
    public async Task AllowInputDeviceAsync(AutoAttachRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        try
        {
            if (await ConfirmInputDeviceAsync(_aliases.NameOf(rule)))
            {
                Change(rule.Id, r => r with { AllowInputDevice = true });
            }
        }
        catch (Exception ex)
        {
            LogFailed(ex);
        }
    }

    public void SetEnabled(Guid ruleId, bool isEnabled) => Change(ruleId, r => r with { Enabled = isEnabled });

    /// <summary>The device stays attached and keeps its name.</summary>
    public void Delete(Guid ruleId)
    {
        _settings.Update(s => s with { AutoAttachRules = [.. s.AutoAttachRules.Where(r => r.Id != ruleId)] });
        LogDeleted(ruleId);
    }

    private Task<bool> ConfirmInputDeviceAsync(string name) =>
        _dialogs.ConfirmAsync("Confirm_AutoInputDeviceTitle", "Confirm_AutoInputDeviceMessage", "Confirm_AutoInputDevice", name);

    private void Change(Guid ruleId, Func<AutoAttachRule, AutoAttachRule> change) =>
        _settings.Update(s => s with { AutoAttachRules = [.. s.AutoAttachRules.Select(r => r.Id == ruleId ? change(r) : r)] });

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-attach rule {RuleId} created for {InstanceId} (matched by {MatchType})")]
    private partial void LogCreated(Guid ruleId, string instanceId, RuleMatchType matchType);

    [LoggerMessage(Level = LogLevel.Information, Message = "Auto-attach rule {RuleId} deleted")]
    private partial void LogDeleted(Guid ruleId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Editing a rule or name failed")]
    private partial void LogFailed(Exception exception);
}
