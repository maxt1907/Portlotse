using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.ViewModels;

namespace Portlotse.App.Views;

public sealed partial class AboutPage : Page
{
    public AboutPage()
    {
        InitializeComponent();
    }

    public AboutViewModel ViewModel { get; } = App.Services.GetRequiredService<AboutViewModel>();
}
