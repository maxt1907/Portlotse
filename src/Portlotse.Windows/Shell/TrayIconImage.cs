using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Portlotse.Windows.Shell;

/// <summary>An icon loaded from an <c>.ico</c> file in the size of the notification area.</summary>
public sealed class TrayIconImage : IDisposable
{
    private HICON _icon;

    private TrayIconImage(HICON icon) => _icon = icon;

    /// <summary>The <c>HICON</c>; valid until disposed.</summary>
    public nint Handle => _icon;

    /// <exception cref="Win32Exception">The file cannot be loaded.</exception>
    public static unsafe TrayIconImage Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        // The notification area is on the primary monitor, whose DPI is the system DPI.
        var dpi = PInvoke.GetDpiForSystem();
        fixed (char* name = path)
        {
            // Not the SafeHandle overload: it would call CloseHandle, but an icon needs DestroyIcon.
            var icon = PInvoke.LoadImage(
                default(HINSTANCE),
                name,
                GDI_IMAGE_TYPE.IMAGE_ICON,
                PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CXSMICON, dpi),
                PInvoke.GetSystemMetricsForDpi(SYSTEM_METRICS_INDEX.SM_CYSMICON, dpi),
                IMAGE_FLAGS.LR_LOADFROMFILE);
            return icon.IsNull ? throw new Win32Exception(Marshal.GetLastPInvokeError()) : new TrayIconImage(new HICON(icon.Value));
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (!_icon.IsNull)
        {
            PInvoke.DestroyIcon(_icon);
            _icon = default;
        }
    }
}
