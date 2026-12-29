using System.Text.Json.Serialization;

namespace Portlotse.Core.Settings;

/// <summary>Restored (not maximized) bounds of the main window.</summary>
/// <param name="X">Left edge in physical pixels (virtual screen coordinates).</param>
/// <param name="Y">Top edge in physical pixels.</param>
/// <param name="Width">Width in effective pixels, so the size fits a monitor with another scale.</param>
/// <param name="Height">Height in effective pixels.</param>
/// <param name="IsMaximized">The window was maximized.</param>
public sealed record WindowPlacement(int X, int Y, double Width, double Height, bool IsMaximized)
{
    [JsonIgnore]
    public bool IsValid => IsSize(Width) && IsSize(Height) && Math.Abs((long)X) < 1_000_000 && Math.Abs((long)Y) < 1_000_000;

    /// <summary>
    /// Returns bounds that are visible on one of the monitors: the monitor the window was on, or centered on the
    /// primary monitor if that one is gone. At least the minimum size, at most the work area.
    /// </summary>
    /// <param name="monitors">Current monitors, not empty.</param>
    /// <param name="minimumWidth">Effective pixels.</param>
    /// <param name="minimumHeight">Effective pixels.</param>
    public PixelRect Fit(IReadOnlyList<MonitorArea> monitors, double minimumWidth, double minimumHeight)
    {
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentOutOfRangeException.ThrowIfZero(monitors.Count);

        var best = monitors.MaxBy(m => Overlap(At(X, Y, m), m.WorkArea))!;
        var isGone = Overlap(At(X, Y, best), best.WorkArea) == 0;
        var monitor = isGone ? monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0] : best;

        var area = monitor.WorkArea;
        var width = Math.Min(Pixels(Math.Max(Width, minimumWidth), monitor), area.Width);
        var height = Math.Min(Pixels(Math.Max(Height, minimumHeight), monitor), area.Height);
        if (isGone)
        {
            return new PixelRect(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height);
        }

        // Windows draws invisible resize borders around a window: a snapped one extends a few pixels beyond the work area.
        var border = Pixels(BorderTolerance, monitor);
        return new PixelRect(
            Math.Clamp(X, area.X - border, area.X + area.Width - width + border),
            Math.Clamp(Y, area.Y, area.Y + area.Height - height + border),
            width,
            height);
    }

    private const double BorderTolerance = 8;

    private static bool IsSize(double value) => value is > 0 and < 100_000;

    private static int Pixels(double effective, MonitorArea monitor) => (int)Math.Round(effective * monitor.Scale);

    private PixelRect At(int x, int y, MonitorArea monitor) => new(x, y, Pixels(Width, monitor), Pixels(Height, monitor));

    private static long Overlap(PixelRect a, PixelRect b)
    {
        var width = Math.Min((long)a.X + a.Width, (long)b.X + b.Width) - Math.Max(a.X, b.X);
        var height = Math.Min((long)a.Y + a.Height, (long)b.Y + b.Height) - Math.Max(a.Y, b.Y);
        return width > 0 && height > 0 ? width * height : 0;
    }
}

/// <summary>Rectangle in physical pixels.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);

/// <summary>A monitor without its taskbar.</summary>
/// <param name="WorkArea">Work area in physical pixels.</param>
/// <param name="Scale">1.0 at 100 %.</param>
/// <param name="IsPrimary">The primary monitor.</param>
public sealed record MonitorArea(PixelRect WorkArea, double Scale, bool IsPrimary);
