namespace SpanBlame.Viewer.Core;

public readonly record struct TimelineTick(double Fraction, TimeSpan Time);

/// <summary>
/// Horizontal time window of the timeline: which slice of the run's relative time is visible.
/// Pure math, so zooming and panning can be unit-tested without a UI.
/// </summary>
public sealed class TimelineViewport
{
    /// <summary>Deepest zoom is the whole run divided by this factor.</summary>
    public const double MaxZoomFactor = 10_000;

    public TimelineViewport(TimeSpan total)
    {
        Total = total < TimeSpan.Zero ? TimeSpan.Zero : total;
        Fit();
    }

    public TimeSpan Total { get; }

    public TimeSpan Start { get; private set; }

    public TimeSpan End { get; private set; }

    public TimeSpan Window => End - Start;

    /// <summary>Shows the whole run.</summary>
    public void Fit()
    {
        Start = TimeSpan.Zero;
        End = Total;
    }

    /// <summary>
    /// Multiplies the visible span by <c>1 / factor</c> while keeping the time under
    /// <paramref name="anchorFraction"/> at the same horizontal position.
    /// </summary>
    public void ZoomAt(double factor, double anchorFraction)
    {
        if (Total <= TimeSpan.Zero || factor <= 0 || double.IsNaN(factor) || double.IsInfinity(factor))
        {
            return;
        }

        anchorFraction = Math.Clamp(anchorFraction, 0, 1);
        var windowTicks = Math.Max(1.0, Window.Ticks);
        var minTicks = Math.Max(1.0, Total.Ticks / MaxZoomFactor);
        var newTicks = Math.Clamp(windowTicks / factor, minTicks, Total.Ticks);
        var anchorTime = Start.Ticks + anchorFraction * windowTicks;
        var newStart = Math.Clamp(anchorTime - anchorFraction * newTicks, 0, Total.Ticks - newTicks);
        Start = TimeSpan.FromTicks((long)Math.Round(newStart));
        End = TimeSpan.FromTicks(Math.Min(Total.Ticks, (long)Math.Round(newStart + newTicks)));
    }

    /// <summary>Shifts the window by a fraction of its current width; positive moves toward later time.</summary>
    public void PanByFraction(double deltaFraction)
    {
        if (Total <= TimeSpan.Zero || double.IsNaN(deltaFraction) || double.IsInfinity(deltaFraction))
        {
            return;
        }

        var windowTicks = Window.Ticks;
        var newStart = Math.Clamp(Start.Ticks + deltaFraction * windowTicks, 0, Total.Ticks - windowTicks);
        Start = TimeSpan.FromTicks((long)Math.Round(newStart));
        End = Start + TimeSpan.FromTicks(windowTicks);
    }

    /// <summary>Converts a time relative to the run start to a 0..1 horizontal position (may fall outside).</summary>
    public double FractionAt(TimeSpan time)
    {
        var windowTicks = Window.Ticks;
        if (windowTicks <= 0)
        {
            return 0;
        }

        return (time.Ticks - Start.Ticks) / (double)windowTicks;
    }

    /// <summary>Converts a 0..1 horizontal position to a time relative to the run start.</summary>
    public TimeSpan TimeAtFraction(double fraction)
        => TimeSpan.FromTicks((long)Math.Round(Start.Ticks + fraction * Window.Ticks));

    /// <summary>Evenly spaced ruler ticks across the visible window, including both edges.</summary>
    public IReadOnlyList<TimelineTick> GetRulerTicks(int intervals = 3)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(intervals);
        if (intervals == 0)
        {
            return [];
        }

        var ticks = new TimelineTick[intervals + 1];
        for (var i = 0; i <= intervals; i++)
        {
            var fraction = i / (double)intervals;
            ticks[i] = new TimelineTick(fraction, TimeAtFraction(fraction));
        }

        return ticks;
    }

    /// <summary>
    /// Returns the visible bar geometry for a span as (left, width) fractions of the canvas,
    /// or <c>null</c> when the span is completely outside the window.
    /// </summary>
    public (double Left, double Width)? GetBar(TimeSpan start, TimeSpan end)
    {
        var left = FractionAt(start);
        var right = FractionAt(end);
        if (right <= 0 || left >= 1)
        {
            return null;
        }

        left = Math.Clamp(left, 0, 1);
        right = Math.Clamp(right, 0, 1);
        return (left, Math.Max(0, right - left));
    }
}
