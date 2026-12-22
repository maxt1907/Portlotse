using System.ComponentModel;
using System.ServiceProcess;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.ServiceControl;

namespace Portlotse.Windows.ServiceControl;

/// <summary>
/// <see cref="IServiceStatusSource"/> based on <see cref="ServiceController"/> (no administrator rights needed).
/// </summary>
public sealed partial class WindowsServiceStatusSource : IServiceStatusSource
{
    /// <summary>ERROR_SERVICE_DOES_NOT_EXIST.</summary>
    private const int ErrorServiceDoesNotExist = 1060;

    private readonly ILogger<WindowsServiceStatusSource> _logger;

    public WindowsServiceStatusSource(ILogger<WindowsServiceStatusSource>? logger = null)
    {
        _logger = logger ?? NullLogger<WindowsServiceStatusSource>.Instance;
    }

    /// <inheritdoc />
    public Task<ServiceState> GetStateAsync(string serviceName, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(serviceName);

        // The service control manager call is synchronous; keep it off the UI thread.
        return Task.Run(() => Query(serviceName), cancellationToken);
    }

    private ServiceState Query(string serviceName)
    {
        using var controller = new ServiceController(serviceName);
        try
        {
            return Map(controller.Status);
        }
        catch (InvalidOperationException ex) when (ex.InnerException is Win32Exception { NativeErrorCode: ErrorServiceDoesNotExist })
        {
            return ServiceState.NotInstalled;
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            LogQueryFailed(ex, serviceName);
            return ServiceState.Unknown;
        }
    }

    private static ServiceState Map(ServiceControllerStatus status) => status switch
    {
        ServiceControllerStatus.Stopped => ServiceState.Stopped,
        ServiceControllerStatus.StartPending => ServiceState.StartPending,
        ServiceControllerStatus.StopPending => ServiceState.StopPending,
        ServiceControllerStatus.Running => ServiceState.Running,
        ServiceControllerStatus.ContinuePending => ServiceState.ContinuePending,
        ServiceControllerStatus.PausePending => ServiceState.PausePending,
        ServiceControllerStatus.Paused => ServiceState.Paused,
        _ => ServiceState.Unknown,
    };

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cannot query service {ServiceName}")]
    private partial void LogQueryFailed(Exception exception, string serviceName);
}
