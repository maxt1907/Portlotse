using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Decides whether attaching a device takes an input device (keyboard, mouse, receiver, game controller, fingerprint
/// reader, …) or a hub away from Windows. Uses the device class; <see cref="InputDeviceHeuristic"/> only if the class is unknown.
/// </summary>
public sealed partial class InputDeviceDetector
{
    // XnaComposite and XboxComposite: Xbox controllers and their wireless adapters. Biometric: fingerprint readers and
    // cameras for Windows Hello.
    private static readonly HashSet<string> InputClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "HIDClass", "Keyboard", "Mouse", "XnaComposite", "XboxComposite", "Biometric",
    };

    private readonly IDeviceClassProvider _classes;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<InputDeviceDetector> _logger;

    public InputDeviceDetector(IDeviceClassProvider classes, TimeProvider timeProvider, ILogger<InputDeviceDetector>? logger = null)
    {
        _classes = classes ?? throw new ArgumentNullException(nameof(classes));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
        _logger = logger ?? NullLogger<InputDeviceDetector>.Instance;
    }

    /// <summary>A slower lookup counts as "class unknown".</summary>
    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    public async Task<bool> IsInputDeviceOrHubAsync(UsbDevice device, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(device);
        DeviceClassInfo? info = null;
        try
        {
            info = await _classes.GetAsync(device.InstanceId, cancellationToken)
                .WaitAsync(Timeout, _timeProvider, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            LogTimeout(device.InstanceId);
        }

        if (info is null || info.Classes.Count == 0)
        {
            var guess = InputDeviceHeuristic.IsInputDeviceOrHub(device);
            LogFallback(device.InstanceId, guess);
            return guess;
        }

        var result = IsInputDeviceOrHub(info);
        LogResult(device.InstanceId, info.Classes, result);
        return result;
    }

    internal static bool IsInputDeviceOrHub(DeviceClassInfo info) =>
        info.Classes.Any(InputClasses.Contains)
        || info.CompatibleIds.Any(id => HasUsbClass(id, "03") || HasUsbClass(id, "09"));

    /// <summary>Matches <c>USB\Class_09</c> and <c>USB\Class_09&amp;SubClass_…</c> (03 = HID, 09 = hub).</summary>
    private static bool HasUsbClass(string compatibleId, string usbClass) =>
        compatibleId.StartsWith(@"USB\Class_" + usbClass, StringComparison.OrdinalIgnoreCase);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device classes of {InstanceId}: {Classes}; input device or hub: {Result}")]
    private partial void LogResult(string instanceId, IReadOnlyList<string> classes, bool result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Device class of {InstanceId} unknown; input device or hub according to its name: {Result}")]
    private partial void LogFallback(string instanceId, bool result);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Device class lookup of {InstanceId} timed out")]
    private partial void LogTimeout(string instanceId);
}
