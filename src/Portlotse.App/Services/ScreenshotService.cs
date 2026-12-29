using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using Portlotse.App.ViewModels;
using Portlotse.Core.Devices;
using Portlotse.Core.Processes;
using Portlotse.Core.Settings;
using Portlotse.Core.Startup;
using Windows.Graphics;
using Windows.Graphics.Imaging;

namespace Portlotse.App.Services;

/// <summary>Renders the pages to PNG files (<c>--demo --capture</c>).</summary>
public sealed partial class ScreenshotService(
    CommandLineOptions options,
    IProcessRunner processes,
    PrerequisiteMonitor prerequisites,
    DeviceStateService devices,
    SettingsViewModel settings,
    ILogger<ScreenshotService> logger)
{
    /// <summary>Size of the window content in effective pixels.</summary>
    private const int Width = 1200;
    private const int Height = 800;

    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(20);

    /// <summary>For the layout and the animations of the controls.</summary>
    private static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(1);

    private static readonly string[] Pages = ["Devices", "AutoAttach", "Settings"];

    /// <summary>Starts this program once per language, because resources are loaded in one language per process.</summary>
    public async Task CaptureAllLanguagesAsync(string folder)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("The path of the program is unknown.");
        foreach (var language in new[] { AppLanguage.English, AppLanguage.German })
        {
            var result = await processes.RunAsync(
                executable,
                ["--demo", "--capture", Path.GetFullPath(folder), "--capture-language", language.ToString()],
                ProcessTimeout,
                CancellationToken.None);
            if (result.TimedOut || result.ExitCode != 0)
            {
                throw new InvalidOperationException($"Capturing in {language} failed (exit code {result.ExitCode}, timed out: {result.TimedOut}).");
            }
        }
    }

    /// <summary>Captures every page in light and dark.</summary>
    public async Task CaptureAsync(MainWindow window, string folder)
    {
        ArgumentNullException.ThrowIfNull(window);
        Directory.CreateDirectory(folder);
        await WaitUntilReadyAsync(window);
        ResizeContent(window);

        var language = options.CaptureLanguage == AppLanguage.German ? "de" : "en";
        foreach (var theme in new[] { AppTheme.Light, AppTheme.Dark })
        {
            // Like the user would, so the settings page shows the theme as selected.
            settings.ThemeIndex = (int)theme;
            foreach (var page in Pages)
            {
                window.ShowPage(page);
                await Task.Delay(SettleTime);
                var name = page == "AutoAttach" ? "auto-attach" : page.ToLowerInvariant();
                await SaveAsync(window.Root, Path.Combine(folder, $"{name}-{theme.ToString().ToLowerInvariant()}-{language}.png"));
            }
        }
    }

    /// <summary>The content of the window is loaded and shows the sample devices.</summary>
    private async Task WaitUntilReadyAsync(MainWindow window)
    {
        var end = DateTimeOffset.UtcNow + ReadyTimeout;
        while (!window.Root.IsLoaded || !prerequisites.IsReady || devices.Devices.Count == 0)
        {
            if (DateTimeOffset.UtcNow > end)
            {
                throw new TimeoutException("The window with the sample devices did not appear.");
            }

            await Task.Delay(100);
        }
    }

    /// <summary>By the difference: AppWindow.ResizeClient adds a title bar, which the content already covers.</summary>
    private static void ResizeContent(MainWindow window)
    {
        var scale = window.Root.XamlRoot.RasterizationScale;
        var size = window.AppWindow.Size;
        window.AppWindow.Resize(new SizeInt32(
            size.Width + (int)Math.Round((Width - window.Root.ActualWidth) * scale),
            size.Height + (int)Math.Round((Height - window.Root.ActualHeight) * scale)));
    }

    private async Task SaveAsync(FrameworkElement element, string path)
    {
        var bitmap = new RenderTargetBitmap();
        await bitmap.RenderAsync(element);

        // Windows limits a window to the size of the screen.
        var scale = element.XamlRoot.RasterizationScale;
        if (bitmap.PixelWidth != (int)(Width * scale) || bitmap.PixelHeight != (int)(Height * scale))
        {
            throw new InvalidOperationException(
                $"The window content is {bitmap.PixelWidth}×{bitmap.PixelHeight} pixels instead of {Width}×{Height} at scale {scale}. Is the screen too small?");
        }

        var pixels = (await bitmap.GetPixelsAsync()).ToArray();
        using var file = File.Create(path);
        using var stream = file.AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, stream);
        encoder.SetPixelData(
            BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore, (uint)bitmap.PixelWidth, (uint)bitmap.PixelHeight, 96 * scale, 96 * scale, pixels);
        await encoder.FlushAsync();
        LogSaved(path);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Screenshot saved: {Path}")]
    private partial void LogSaved(string path);
}
