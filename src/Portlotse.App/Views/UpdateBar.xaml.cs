using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml.Controls;
using Portlotse.App.ViewModels;

namespace Portlotse.App.Views;

/// <summary>Progress or failure of an update, above all pages.</summary>
public sealed partial class UpdateBar : UserControl
{
    public UpdateBar()
    {
        InitializeComponent();
    }

    public UpdateViewModel ViewModel { get; } = App.Services.GetRequiredService<UpdateViewModel>();
}
