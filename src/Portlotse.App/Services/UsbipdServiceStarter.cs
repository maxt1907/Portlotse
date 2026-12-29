using Portlotse.Core.Prerequisites;
using Portlotse.Core.ServiceControl;

namespace Portlotse.App.Services;

/// <summary>Starts the usbipd service (one UAC prompt) and describes failures.</summary>
public sealed class UsbipdServiceStarter(IServiceController services, ILocalizer localizer)
{
    /// <summary>Returns the localized error, or <c>null</c> if the service is running.</summary>
    public async Task<string?> StartAsync(CancellationToken cancellationToken)
    {
        var result = await services.StartAsync(PrerequisiteReport.UsbipdServiceName, cancellationToken);
        return result.Outcome switch
        {
            ServiceStartOutcome.Started => null,
            ServiceStartOutcome.Declined => localizer.GetString("Setup_ServiceDeclined"),
            ServiceStartOutcome.TimedOut => localizer.GetString("Setup_ServiceTimedOut"),
            ServiceStartOutcome.NotInstalled => localizer.GetString("Setup_ServiceNotInstalled"),
            _ => localizer.Format("Setup_ServiceFailed", result.ExitCode),
        };
    }
}
