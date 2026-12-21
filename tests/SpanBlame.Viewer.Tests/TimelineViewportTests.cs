using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class TimelineViewportTests
{
    private static TimeSpan Ms(double value) => TimeSpan.FromMilliseconds(value);

    [Fact]
    public void Fit_ShowsWholeRun()
    {
        var viewport = new TimelineViewport(Ms(100));
        Assert.Equal(TimeSpan.Zero, viewport.Start);
        Assert.Equal(Ms(100), viewport.End);
        Assert.Equal(Ms(100), viewport.Window);
    }

    [Fact]
    public void ZoomAt_KeepsAnchorTimeUnderAnchorFraction()
    {
        var viewport = new TimelineViewport(Ms(100));
        viewport.ZoomAt(2, 0.5);

        Assert.Equal(Ms(50), viewport.Window);
        Assert.Equal(Ms(25), viewport.Start);
        Assert.Equal(Ms(75), viewport.End);
        Assert.Equal(0.5, viewport.FractionAt(Ms(50)), 6);
    }

    [Fact]
    public void ZoomAt_CursorAtEdgeDoesNotMoveAnchor()
    {
        var viewport = new TimelineViewport(Ms(100));
        viewport.ZoomAt(4, 0.25);

        Assert.Equal(Ms(25), viewport.Window);
        Assert.Equal(Ms(18.75), viewport.Start);
        Assert.Equal(Ms(43.75), viewport.End);
        Assert.Equal(0.25, viewport.FractionAt(Ms(25)), 6);
    }

    [Fact]
    public void ZoomAt_ClampsToWindowAndMaxZoom()
    {
        var viewport = new TimelineViewport(Ms(100));
        viewport.ZoomAt(0.001, 0.5);
        Assert.Equal(Ms(100), viewport.Window);
        Assert.Equal(TimeSpan.Zero, viewport.Start);

        for (var i = 0; i < 40; i++)
        {
            viewport.ZoomAt(4, 0.5);
        }

        var minimum = TimeSpan.FromTicks((long)(Ms(100).Ticks / TimelineViewport.MaxZoomFactor));
        Assert.True(viewport.Window >= minimum);
        Assert.True(viewport.Start >= TimeSpan.Zero);
        Assert.True(viewport.End <= Ms(100));
    }

    [Fact]
    public void PanByFraction_ClampsToBounds()
    {
        var viewport = new TimelineViewport(Ms(100));
        viewport.ZoomAt(2, 0.5); // 25..75
        viewport.PanByFraction(0.5); // +25ms -> 50..100

        Assert.Equal(Ms(50), viewport.Start);
        Assert.Equal(Ms(100), viewport.End);

        viewport.PanByFraction(10);
        Assert.Equal(Ms(50), viewport.Start);

        viewport.PanByFraction(-10);
        Assert.Equal(TimeSpan.Zero, viewport.Start);
        Assert.Equal(Ms(50), viewport.End);
    }

    [Fact]
    public void PanByFraction_PreservesWindowWidth()
    {
        var viewport = new TimelineViewport(Ms(100));
        viewport.ZoomAt(4, 0.5);
        var window = viewport.Window;
        viewport.PanByFraction(0.1);
        Assert.Equal(window, viewport.Window);
    }

    [Fact]
    public void RulerTicks_AreEvenlySpacedAcrossWindow()
    {
        var viewport = new TimelineViewport(Ms(15.42));
        // ReSharper disable once RedundantArgumentDefaultValue
        var ticks = viewport.GetRulerTicks(3);

        Assert.Equal(4, ticks.Count);
        Assert.Equal(0, ticks[0].Fraction, 9);
        Assert.Equal("+0.00 ms", ValueFormatter.FormatRelative(ticks[0].Time, DurationFormat.Auto));
        Assert.Equal("+15.42 ms", ValueFormatter.FormatRelative(ticks[3].Time, DurationFormat.Auto));
        Assert.Equal(Ms(5.14), ticks[1].Time);
        Assert.Equal(Ms(10.28), ticks[2].Time);
        Assert.Equal(0.0, ticks[0].Fraction + 1.0 / 3 - ticks[1].Fraction, 9);
    }

    [Fact]
    public void GetBar_ReturnsVisibleFractionsOrNull()
    {
        var viewport = new TimelineViewport(Ms(100));
        var bar = viewport.GetBar(Ms(10), Ms(20));
        Assert.NotNull(bar);
        Assert.Equal(0.1, bar.Value.Left, 6);
        Assert.Equal(0.1, bar.Value.Width, 6);

        viewport.ZoomAt(2, 0.5); // 25..75
        Assert.Null(viewport.GetBar(Ms(10), Ms(20)));

        var clipped = viewport.GetBar(Ms(20), Ms(50));
        Assert.NotNull(clipped);
        Assert.Equal(0.0, clipped.Value.Left, 6);
        Assert.Equal(0.5, clipped.Value.Width, 6);

        var rightClipped = viewport.GetBar(Ms(50), Ms(90));
        Assert.NotNull(rightClipped);
        Assert.Equal(0.5, rightClipped.Value.Left, 6);
        Assert.Equal(0.5, rightClipped.Value.Width, 6);
    }

    [Fact]
    public void ZeroTotal_DoesNotThrow()
    {
        var viewport = new TimelineViewport(TimeSpan.Zero);
        viewport.ZoomAt(2, 0.5);
        viewport.PanByFraction(0.5);
        Assert.Equal(TimeSpan.Zero, viewport.Start);
        Assert.Equal(TimeSpan.Zero, viewport.End);
        Assert.Equal(0, viewport.FractionAt(TimeSpan.Zero));
        // ReSharper disable once RedundantArgumentDefaultValue
        Assert.Equal(4, viewport.GetRulerTicks(3).Count);
        Assert.Equal(TimeSpan.Zero, viewport.TimeAtFraction(0.5));
    }
}
