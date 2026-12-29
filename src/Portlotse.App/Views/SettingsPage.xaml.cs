using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;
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

    /// <summary>In a small window, the result would open below the visible part of the page.</summary>
    private void OnCheckResultSizeChanged(object sender, SizeChangedEventArgs e)
    {
        // Only when it opens, not when the page is loaded or resized.
        if (e.PreviousSize is { Width: > 0, Height: 0 } && e.NewSize.Height > 0)
        {
            ((UIElement)sender).StartBringIntoView();
        }
    }
}
