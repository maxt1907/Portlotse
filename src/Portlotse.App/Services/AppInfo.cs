using System.Reflection;
using Portlotse.Core.Startup;

namespace Portlotse.App.Services;

/// <summary>Static facts about the running app.</summary>
public sealed class AppInfo
{
    public AppInfo(CommandLineOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        Options = options;
        Version = typeof(AppInfo).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "0.0.0";
    }

    public CommandLineOptions Options { get; }

    public bool IsDemo => Options.Demo;

    /// <summary>Version shown to the user (from <c>-p:Version=</c> in the CI and release workflows).</summary>
    public string Version { get; }

    public static Uri RepositoryUri { get; } = new("https://github.com/maxt1907/Portlotse");

    public static Uri LicenseUri { get; } = new("https://github.com/maxt1907/Portlotse/blob/main/LICENSE");

    public static Uri FluentIconsUri { get; } = new("https://github.com/microsoft/fluentui-system-icons");

    /// <summary>The HTTPS address of linux-usb.org.</summary>
    public static Uri UsbIdsUri { get; } = new("https://linux-usb.sourceforge.net/usb-ids.html");

    public static Uri UsbipdUri { get; } = new("https://github.com/dorssel/usbipd-win");

    public static Uri UsbipdReleasesUri { get; } = new("https://github.com/dorssel/usbipd-win/releases");

    public static Uri WslInstallDocsUri { get; } = new("https://learn.microsoft.com/windows/wsl/install");
}
