using FluentAssertions;
using Portlotse.Core.Settings;
using Xunit;

namespace Portlotse.Core.Tests.Settings;

public class WindowPlacementTests
{
    private const double MinimumWidth = 720;
    private const double MinimumHeight = 480;

    private static readonly MonitorArea Primary = new(new PixelRect(0, 0, 1920, 1040), 1, IsPrimary: true);

    /// <summary>4K at 150 %, right of the primary monitor.</summary>
    private static readonly MonitorArea Right = new(new PixelRect(1920, 0, 3840, 2100), 1.5, IsPrimary: false);

    private static PixelRect Fit(WindowPlacement placement, params MonitorArea[] monitors) =>
        placement.Fit(monitors, MinimumWidth, MinimumHeight);

    [Fact]
    public void Visible_window_stays_where_it_was()
    {
        Fit(new(100, 50, 1000, 700, false), Primary, Right).Should().Be(new PixelRect(100, 50, 1000, 700));
    }

    [Fact]
    public void Size_follows_the_scale_of_the_monitor()
    {
        Fit(new(2000, 100, 1000, 700, false), Primary, Right).Should().Be(new PixelRect(2000, 100, 1500, 1050));
    }

    [Fact]
    public void Window_on_a_removed_monitor_is_centered_on_the_primary_one()
    {
        var other = new MonitorArea(new PixelRect(-1280, 0, 1280, 1000), 1, IsPrimary: false);

        Fit(new(3000, 100, 1000, 700, false), other, Primary).Should().Be(new PixelRect(460, 170, 1000, 700));
    }

    [Fact]
    public void Window_on_a_monitor_left_of_the_primary_one_is_restored()
    {
        var left = new MonitorArea(new PixelRect(-1920, -200, 1920, 1040), 1, IsPrimary: false);

        Fit(new(-1800, -100, 1000, 700, false), Primary, left).Should().Be(new PixelRect(-1800, -100, 1000, 700));
    }

    [Theory]
    [InlineData(1800, 900, 928, 348)] // mostly beyond the lower right corner
    [InlineData(-900, 100, -8, 100)] // mostly beyond the left edge
    [InlineData(100, -300, 100, 0)] // title bar above the screen
    public void Partly_hidden_window_is_moved_into_view(int x, int y, int expectedX, int expectedY)
    {
        Fit(new(x, y, 1000, 700, false), Primary).Should().Be(new PixelRect(expectedX, expectedY, 1000, 700));
    }

    [Fact]
    public void Snapped_window_with_its_invisible_borders_is_not_moved()
    {
        Fit(new(-7, 0, 974, 1047, false), Primary).Should().Be(new PixelRect(-7, 0, 974, 1040));
    }

    [Fact]
    public void Size_is_limited_to_the_minimum_and_the_work_area()
    {
        Fit(new(0, 0, 100, 100, false), Primary).Should().Be(new PixelRect(0, 0, 720, 480));
        Fit(new(0, 0, 5000, 5000, true), Primary).Should().Be(new PixelRect(0, 0, 1920, 1040));

        var tiny = new MonitorArea(new PixelRect(0, 0, 800, 560), 1.25, IsPrimary: true);
        Fit(new(0, 0, 720, 480, false), tiny).Should().Be(new PixelRect(0, 0, 800, 560));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(0)]
    [InlineData(1e9)]
    public void Nonsense_is_not_valid(double width)
    {
        new WindowPlacement(0, 0, width, 500, false).IsValid.Should().BeFalse();
    }
}
