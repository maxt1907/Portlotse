namespace Portlotse.App.Services;

/// <summary>Files and folders used by the app (unpackaged: below <c>%LOCALAPPDATA%\Portlotse</c>).</summary>
public static class AppPaths
{
    public static string DataDirectory { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Portlotse");

    public static string SettingsFile { get; } = Path.Combine(DataDirectory, "settings.json");

    /// <summary>Demo mode must not change the real settings.</summary>
    public static string DemoSettingsFile { get; } = Path.Combine(DataDirectory, "settings-demo.json");

    /// <summary>When each device was last seen connected.</summary>
    public static string LastSeenFile { get; } = Path.Combine(DataDirectory, "last-seen.json");

    /// <summary>Installers of new versions, deleted at the next start.</summary>
    public static string UpdateDirectory { get; } = Path.Combine(DataDirectory, "updates");

    public static string LogDirectory { get; } = Path.Combine(DataDirectory, "logs");

    /// <summary>Log of the last update, written by the installer.</summary>
    public static string SetupLogFile { get; } = Path.Combine(LogDirectory, "setup.log");

    /// <summary>Icon of the window, the taskbar and the tray.</summary>
    public static string IconFile { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "app-icon.ico");

    /// <summary>Names of the USB vendors.</summary>
    public static string UsbIdsFile { get; } = Path.Combine(AppContext.BaseDirectory, "Assets", "usb.ids");
}
