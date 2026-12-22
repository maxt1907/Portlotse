using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.ViewModels;

namespace Portlotse.App.Views;

public sealed partial class SettingsPage : Page
{
    public SettingsPage()
    {
        InitializeComponent();
    }

    public SettingsViewModel ViewModel { get; } = App.Services.GetRequiredService<SettingsViewModel>();

    public UpdateViewModel Updates { get; } = App.Services.GetRequiredService<UpdateViewModel>();
}
