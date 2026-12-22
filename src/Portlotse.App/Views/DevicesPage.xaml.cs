using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using Portlotse.App.Services;
using Portlotse.App.ViewModels;
using Portlotse.Core.AutoAttach;

namespace Portlotse.App.Views;

public sealed partial class DevicesPage : Page
{
    private readonly ILocalizer _localizer = App.Services.GetRequiredService<ILocalizer>();

    /// <summary>Below this page width the state badges are hidden.</summary>
    private const double NarrowWidth = 700;

    public DevicesPage()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ViewModel.IsNarrow = e.NewSize.Width < NarrowWidth;
    }

    public DevicesViewModel ViewModel { get; } = App.Services.GetRequiredService<DevicesViewModel>();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        base.OnNavigatedTo(e);
        if (ViewModel.RefreshCommand.CanExecute(null))
        {
            ViewModel.RefreshCommand.Execute(null);
        }
    }

    /// <summary>Ctrl+F.</summary>
    private void OnSearchInvoked(KeyboardAccelerator sender, KeyboardAcceleratorInvokedEventArgs args) =>
        args.Handled = SearchBox.Focus(FocusState.Keyboard);

    /// <summary>Right click, long press, Shift+F10 and the menu key.</summary>
    private void OnDeviceContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        var element = args.OriginalSource as DependencyObject;
        while (element is not null and not ListViewItem)
        {
            element = VisualTreeHelper.GetParent(element);
        }

        if (element is not ListViewItem container || DeviceList.ItemFromContainer(container) is not DeviceItemViewModel item)
        {
            return;
        }

        var menu = CreateMenu(item);
        if (args.TryGetPosition(container, out var position))
        {
            menu.ShowAt(container, new FlyoutShowOptions { Position = position });
        }
        else
        {
            menu.ShowAt(container);
        }

        args.Handled = true;
    }

    private void OnMoreClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: DeviceItemViewModel item } button)
        {
            CreateMenu(item).ShowAt(button);
        }
    }

    /// <summary>Built on demand, so the enabled items match the device at the moment the menu opens.</summary>
    private MenuFlyout CreateMenu(DeviceItemViewModel item)
    {
        var actions = item.Actions;
        var menu = new MenuFlyout();

        void Add(string text, System.Windows.Input.ICommand? command, bool enabled) =>
            menu.Items.Add(new MenuFlyoutItem { Text = text, Command = enabled ? command : null, IsEnabled = enabled });

        Add(_localizer.GetString("DeviceMenu_Bind"), item.BindCommand, item.IsIdle && actions.CanBind);
        Add(_localizer.GetString("DeviceMenu_Unbind"), item.UnbindCommand, item.IsIdle && actions.CanUnbind);
        if (actions.CanForceShare)
        {
            Add(_localizer.GetString("DeviceMenu_ForceShare"), item.ForceShareCommand, item.IsIdle);
        }

        if (actions.CanDetach)
        {
            Add(_localizer.GetString("DeviceMenu_DetachAndUnbind"), item.DetachAndUnbindCommand, item.IsIdle);
        }

        menu.Items.Add(new MenuFlyoutSeparator());

        Add(
            ViewModel.HasRule(item.Device) ? _localizer.GetString("DeviceMenu_EditRule") : _localizer.GetString("DeviceMenu_CreateRule"),
            item.CreateRuleCommand,
            AutoAttachRule.CanCreateFor(item.Device));
        Add(_localizer.GetString("DeviceMenu_Rename"), item.RenameCommand, enabled: true);
        Add(_localizer.GetString("DeviceMenu_CopyInstanceId"), item.CopyInstanceIdCommand, enabled: true);
        return menu;
    }
}
