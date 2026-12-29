using Portlotse.App.Services;

namespace Portlotse.App.ViewModels;

/// <summary>About page.</summary>
public sealed class AboutViewModel
{
    public AboutViewModel(AppInfo appInfo, ILocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(appInfo);
        ArgumentNullException.ThrowIfNull(localizer);
        VersionText = localizer.Format("About_Version", appInfo.Version);
    }

    public string VersionText { get; }

    public Uri RepositoryUri { get; } = AppInfo.RepositoryUri;

    public Uri LicenseUri { get; } = AppInfo.LicenseUri;

    public Uri UsbipdUri { get; } = AppInfo.UsbipdUri;

    public Uri FluentIconsUri { get; } = AppInfo.FluentIconsUri;

    public Uri UsbIdsUri { get; } = AppInfo.UsbIdsUri;
}
