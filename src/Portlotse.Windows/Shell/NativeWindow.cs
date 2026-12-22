using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.HiDpi;

namespace Portlotse.Windows.Shell;

/// <summary>Window and monitor functions the Windows App SDK does not offer.</summary>
public static class NativeWindow
{
    private const double DefaultDpi = 96;

    /// <summary>Scale of the monitor the window is on (1.0 at 100 %).</summary>
    public static double GetWindowScale(nint window)
    {
        var dpi = PInvoke.GetDpiForWindow(new HWND(window));
        return dpi == 0 ? 1 : dpi / DefaultDpi;
    }

    /// <summary>Scale of a monitor (1.0 at 100 %).</summary>
    public static double GetMonitorScale(nint monitor) =>
        PInvoke.GetDpiForMonitor(new HMONITOR(monitor), MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpi, out _).Succeeded
            ? dpi / DefaultDpi
            : 1;

    /// <summary>Brings the window to the front, if Windows allows it.</summary>
    public static void BringToFront(nint window) => PInvoke.SetForegroundWindow(new HWND(window));

    /// <summary>
    /// Lets another process bring its window to the front. Only works while this process is allowed to do so itself,
    /// e.g. right after the user started it.
    /// </summary>
    public static void AllowForeground(uint processId) => PInvoke.AllowSetForegroundWindow(processId);
}
