using Microsoft.UI.Xaml.Controls;
using Portlotse.App.Services;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;

namespace Portlotse.App.Views;

/// <summary>Creates or edits a rule: the display name, and how the device is recognized and why.</summary>
public sealed partial class RuleDialog : ContentDialog
{
    public RuleDialog(AutoAttachRule rule, bool isNew, string? alias, string originalName, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(localizer);
        InitializeComponent();

        Title = localizer.GetString(isNew ? "RuleDialog_CreateTitle" : "RuleDialog_EditTitle");
        PrimaryButtonText = localizer.GetString(isNew ? "RuleDialog_Create" : "Dialog_Save");
        CloseButtonText = localizer.GetString("Confirm_Cancel");
        NameBox.Text = alias ?? string.Empty;
        NameBox.PlaceholderText = originalName;
        NameBox.MaxLength = DeviceAliases.MaximumLength;
        MatchText.Text = localizer.GetString("RuleMatch_" + rule.MatchType);
        ReasonText.Text = localizer.GetString("RuleMatchReason_" + rule.MatchType);
        IdText.Text = localizer.DescribeIdentity(rule);
    }

    /// <summary>The entered name; empty for the name from Windows.</summary>
    public string DisplayName => NameBox.Text;
}
