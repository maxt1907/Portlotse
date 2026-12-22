using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.ViewModels;

namespace Portlotse.App.Views;

public sealed partial class SetupPage : Page
{
    public SetupPage()
    {
        InitializeComponent();
    }

    public SetupViewModel ViewModel { get; } = App.Services.GetRequiredService<SetupViewModel>();
}
