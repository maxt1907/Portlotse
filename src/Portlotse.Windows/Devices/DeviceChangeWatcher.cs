using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Devices;
using Windows.Win32;
using Windows.Win32.Devices.DeviceAndDriverInstallation;

namespace Portlotse.Windows.Devices;

/// <summary>
/// <see cref="IDeviceChangeSource"/> via <c>CM_Register_Notification</c> for the USB device interface class.
/// Needs no window. Attaching and detaching also raise events, because Windows re-enumerates the device.
/// </summary>
public sealed partial class DeviceChangeWatcher : IDeviceChangeSource, IDisposable
{
    private readonly ILogger<DeviceChangeWatcher> _logger;
    private readonly Lock _lock = new();

    // Windows keeps a pointer to the delegate: it must live as long as the registration.
    private readonly PCM_NOTIFY_CALLBACK _callback;
    private SafeHandle? _registration;
    private bool _disposed;

    public unsafe DeviceChangeWatcher(ILogger<DeviceChangeWatcher>? logger = null)
    {
        _logger = logger ?? NullLogger<DeviceChangeWatcher>.Instance;
        _callback = OnNotification;
    }

    /// <inheritdoc />
    public event EventHandler? Changed;

    /// <summary>Whether Windows accepted the registration.</summary>
    public bool IsListening
    {
        get
        {
            lock (_lock)
            {
                return _registration is not null;
            }
        }
    }

    /// <inheritdoc />
    public unsafe void Start()
    {
        lock (_lock)
        {
            if (_registration is not null || _disposed)
            {
                return;
            }

            var filter = new CM_NOTIFY_FILTER
            {
                cbSize = (uint)sizeof(CM_NOTIFY_FILTER),
                FilterType = CM_NOTIFY_FILTER_TYPE.CM_NOTIFY_FILTER_TYPE_DEVICEINTERFACE,
            };
            filter.u.DeviceInterface.ClassGuid = PInvoke.GUID_DEVINTERFACE_USB_DEVICE;

            var result = PInvoke.CM_Register_Notification(filter, null, _callback, out var registration);
            if (result != CONFIGRET.CR_SUCCESS)
            {
                registration.Dispose();
                LogRegisterFailed((uint)result);
                return;
            }

            _registration = registration;
            LogListening();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        SafeHandle? registration;
        lock (_lock)
        {
            _disposed = true;
            registration = _registration;
            _registration = null;
        }

        // Waits for running callbacks, which therefore must not need the lock.
        registration?.Dispose();
    }

    private unsafe uint OnNotification(HCMNOTIFICATION notification, void* context, CM_NOTIFY_ACTION action, CM_NOTIFY_EVENT_DATA* data, uint size)
    {
        try
        {
            LogNotification((int)action);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            // An exception must not reach the native caller.
            LogCallbackFailed(ex);
        }

        return 0; // ERROR_SUCCESS
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Listening for USB device changes")]
    private partial void LogListening();

    [LoggerMessage(Level = LogLevel.Error, Message = "Cannot listen for USB device changes (CONFIGRET {Result}); only polling is active")]
    private partial void LogRegisterFailed(uint result);

    [LoggerMessage(Level = LogLevel.Debug, Message = "USB device change: {Action}")]
    private partial void LogNotification(int action);

    [LoggerMessage(Level = LogLevel.Error, Message = "Handling a USB device change failed")]
    private partial void LogCallbackFailed(Exception exception);
}
