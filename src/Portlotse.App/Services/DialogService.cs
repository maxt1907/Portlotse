using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.Views;
using Portlotse.Core.AutoAttach;
using Portlotse.Core.Devices;

namespace Portlotse.App.Services;

/// <summary>
/// Shows dialogs in the main window. Never throws: a dialog that cannot be shown counts as canceled. Used on the UI
/// thread only.
/// </summary>
public sealed partial class DialogService
{
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromSeconds(10);

    private readonly ILocalizer _localizer;
    private readonly ILogger<DialogService> _logger;
    private FrameworkElement? _root;

    /// <summary>XAML allows only one open dialog at a time.</summary>
    private bool _isOpen;

    public DialogService(ILocalizer localizer, ILogger<DialogService> logger)
    {
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>Connects the service to the window; call after the window content exists.</summary>
    public void Attach(FrameworkElement root) => _root = root;

    /// <summary>Asks the user; anything but an explicit yes counts as no.</summary>
    public Task<bool> ConfirmAsync(string titleKey, string messageKey, string buttonKey, string deviceName) => ShowAsync(() => new ContentDialog
    {
        Title = _localizer.Format(titleKey, deviceName),
        Content = new TextBlock { Text = _localizer.GetString(messageKey), TextWrapping = TextWrapping.Wrap },
        PrimaryButtonText = _localizer.GetString(buttonKey),
        CloseButtonText = _localizer.GetString("Confirm_Cancel"),
        DefaultButton = ContentDialogButton.Close,
    });

    /// <summary>Asks for a display name. Returns <c>null</c> if canceled; an empty text removes the name.</summary>
    public async Task<string?> RenameAsync(string? alias, string originalName)
    {
        TextBox? box = null;
        var isConfirmed = await ShowAsync(() =>
        {
            box = new TextBox { Text = alias ?? string.Empty, PlaceholderText = originalName, MaxLength = DeviceAliases.MaximumLength };
            AutomationProperties.SetName(box, _localizer.GetString("Rename_Name"));
            box.SelectAll();
            return new ContentDialog
            {
                Title = _localizer.GetString("Rename_Title"),
                Content = new StackPanel
                {
                    Spacing = 8,
                    Children =
                    {
                        box,
                        new TextBlock { Text = _localizer.GetString("Rename_Hint"), TextWrapping = TextWrapping.Wrap },
                    },
                },
                PrimaryButtonText = _localizer.GetString("Dialog_Save"),
                CloseButtonText = _localizer.GetString("Confirm_Cancel"),
                DefaultButton = ContentDialogButton.Primary,
            };
        });
        return isConfirmed ? box?.Text : null;
    }

    /// <summary>Tells the user about a new version. The dialog stays open while the user reads what is new.</summary>
    /// <param name="version">The new version.</param>
    /// <param name="currentVersion">The running version.</param>
    /// <param name="canInstall">Portlotse can install it; otherwise accepting opens the release page.</param>
    /// <param name="showNews">Opens the release page.</param>
    public async Task<UpdateAnswer> OfferUpdateAsync(string version, string currentVersion, bool canInstall, Action showNews)
    {
        CheckBox? turnOff = null;
        var isAccepted = await ShowAsync(() =>
        {
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(new TextBlock { Text = _localizer.Format("Update_CurrentVersion", currentVersion), TextWrapping = TextWrapping.Wrap });
            content.Children.Add(new TextBlock
            {
                Text = canInstall ? _localizer.GetString("Update_InstallHint") : _localizer.GetString("Update_PortableHint"),
                TextWrapping = TextWrapping.Wrap,
            });
            turnOff = new CheckBox { Content = _localizer.GetString("Update_DontShowAgain") };
            AutomationProperties.SetAutomationId(turnOff, "DontShowAgain");
            content.Children.Add(turnOff);

            var dialog = new ContentDialog
            {
                Title = _localizer.Format("Update_Available", version),
                Content = content,
                PrimaryButtonText = _localizer.GetString("Update_Now"),
                SecondaryButtonText = _localizer.GetString("Update_WhatsNew"),
                CloseButtonText = _localizer.GetString("Update_NotNow"),
                DefaultButton = ContentDialogButton.Primary,
            };
            dialog.SecondaryButtonClick += (_, args) =>
            {
                args.Cancel = true;
                showNews();
            };
            return dialog;
        });
        return new UpdateAnswer(isAccepted, turnOff?.IsChecked == true);
    }

    /// <summary>Shows the rule editor. Returns the display name, or <c>null</c> if canceled.</summary>
    public async Task<string?> EditRuleAsync(AutoAttachRule rule, bool isNew, string? alias, string originalName)
    {
        RuleDialog? dialog = null;
        var isConfirmed = await ShowAsync(() => dialog = new RuleDialog(rule, isNew, alias, originalName, _localizer));
        return isConfirmed ? dialog?.DisplayName : null;
    }

    private async Task<bool> ShowAsync(Func<ContentDialog> create)
    {
        if (_isOpen || _root is null)
        {
            return false;
        }

        _isOpen = true;
        try
        {
            await WaitUntilLoadedAsync(_root);
            var dialog = create();
            dialog.XamlRoot = _root.XamlRoot;

            // Dialogs live outside the themed root element.
            dialog.RequestedTheme = _root.ActualTheme;
            return await dialog.ShowAsync() == ContentDialogResult.Primary;
        }
        catch (Exception ex)
        {
            LogDialogFailed(ex);
            return false;
        }
        finally
        {
            _isOpen = false;
        }
    }

    /// <summary>The window may just have been opened for the dialog (tray menu).</summary>
    private static async Task WaitUntilLoadedAsync(FrameworkElement element)
    {
        if (element.IsLoaded)
        {
            return;
        }

        var loaded = new TaskCompletionSource();
        void OnLoaded(object sender, RoutedEventArgs args) => loaded.TrySetResult();
        element.Loaded += OnLoaded;
        try
        {
            await loaded.Task.WaitAsync(LoadTimeout);
        }
        finally
        {
            element.Loaded -= OnLoaded;
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Showing a dialog failed")]
    private partial void LogDialogFailed(Exception exception);
}

/// <summary>Answer to <see cref="DialogService.OfferUpdateAsync"/>.</summary>
/// <param name="IsAccepted">"Update now".</param>
/// <param name="TurnOff">"Don't show again".</param>
public sealed record UpdateAnswer(bool IsAccepted, bool TurnOff);
