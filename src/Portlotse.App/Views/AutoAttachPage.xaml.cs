using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.Services;
using Portlotse.App.ViewModels;

namespace Portlotse.App.Views;

public sealed partial class AutoAttachPage : Page
{
    private readonly ILocalizer _localizer = App.Services.GetRequiredService<ILocalizer>();

    public AutoAttachPage()
    {
        InitializeComponent();
    }

    public AutoAttachViewModel ViewModel { get; } = App.Services.GetRequiredService<AutoAttachViewModel>();

    /// <summary>Offers the devices known at this moment.</summary>
    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        var menu = new MenuFlyout();
        foreach (var candidate in ViewModel.GetCandidates())
        {
            var item = new MenuFlyoutItem
            {
                Text = candidate.Device.IsConnected ? candidate.Name : _localizer.Format("AutoAttach_NotConnectedName", candidate.Name),
            };

            // Never throws.
            item.Click += (_, _) => _ = ViewModel.CreateRuleAsync(candidate.Device);
            menu.Items.Add(item);
        }

        if (menu.Items.Count == 0)
        {
            menu.Items.Add(new MenuFlyoutItem { Text = _localizer.GetString("AutoAttach_NoCandidates"), IsEnabled = false });
        }

        menu.ShowAt((FrameworkElement)sender);
    }
}
