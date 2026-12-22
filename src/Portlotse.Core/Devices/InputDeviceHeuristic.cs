using System.Text.RegularExpressions;
using Portlotse.Core.Usbipd;

namespace Portlotse.Core.Devices;

/// <summary>
/// Guesses from the name whether attaching a device takes a keyboard, mouse, receiver, game controller, fingerprint
/// reader or hub away from Windows. Only the fallback of <see cref="InputDeviceDetector"/>, which uses the device class.
/// </summary>
/// <remarks>
/// The description is the localized Windows device name (for composite devices the names of all interfaces). Only
/// English and German names are recognized, and every "USB Input Device" (HID) matches, whatever it is.
/// </remarks>
public static partial class InputDeviceHeuristic
{
    public static bool IsInputDeviceOrHub(UsbDevice device)
    {
        ArgumentNullException.ThrowIfNull(device);
        return Pattern().IsMatch(device.Description);
    }

    [GeneratedRegex(
        @"input device|eingabegerät|keyboard|tastatur|\bmouse\b|\bmaus\b|receiver|empfänger|game ?pad|game ?controller|joystick|xbox|fingerprint|fingerabdruck|\bhid\b|\bhub\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}
