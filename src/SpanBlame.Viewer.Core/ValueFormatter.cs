using System.Globalization;

namespace SpanBlame.Viewer.Core;

/// <summary>Display formatting for the values shown in SpanBlame.Viewer.</summary>
public static class ValueFormatter
{
    private const string _minus = "\u2212";
    private const string _upArrow = "\u2191";
    private const string _downArrow = "\u2193";
    private static readonly CultureInfo _culture = CultureInfo.InvariantCulture;

    private static readonly string[] _decimalBytes = ["B", "KB", "MB", "GB", "TB", "PB"];
    private static readonly string[] _binaryBytes = ["B", "KiB", "MiB", "GiB", "TiB", "PiB"];

    /// <summary>Formats a byte count using decimal (KB/MB) or binary (KiB/MiB) units.</summary>
    public static string FormatBytes(long bytes, ByteUnits units)
    {
        if (bytes == 0)
        {
            return "0 B";
        }

        var negative = bytes < 0;
        var magnitude = negative ? (decimal)(-(bytes + 1)) + 1 : bytes;
        var step = units == ByteUnits.Iec ? 1024m : 1000m;
        var names = units == ByteUnits.Iec ? _binaryBytes : _decimalBytes;
        var value = magnitude;
        var index = 0;
        while (value >= step && index < names.Length - 1)
        {
            value /= step;
            index++;
        }

        var text = index == 0
            ? ((long)value).ToString(_culture) + " B"
            : value.ToString("0.0", _culture) + " " + names[index];
        return negative ? _minus + text : text;
    }

    /// <summary>Formats a duration as milliseconds, or seconds when automatic and at least one second.</summary>
    public static string FormatDuration(TimeSpan duration, DurationFormat format)
    {
        var negative = duration < TimeSpan.Zero;
        var abs = negative ? duration.Negate() : duration;
        var text = format == DurationFormat.Auto && abs.TotalSeconds >= 1
            ? abs.TotalSeconds.ToString("0.00", _culture) + " s"
            : abs.TotalMilliseconds.ToString("0.00", _culture) + " ms";
        return negative ? _minus + text : text;
    }

    /// <summary>Formats a time relative to the run's earliest start, for example "+3.18 ms".</summary>
    public static string FormatRelative(TimeSpan offset, DurationFormat format)
    {
        var sign = offset < TimeSpan.Zero ? _minus : "+";
        var abs = offset < TimeSpan.Zero ? offset.Negate() : offset;
        return sign + FormatDuration(abs, format);
    }

    /// <summary>Formats a duration delta with a sign and direction arrow, for example "+10.19 ms ↑".</summary>
    public static string FormatDeltaDuration(TimeSpan delta, DurationFormat format)
    {
        if (delta == TimeSpan.Zero)
        {
            return FormatDuration(TimeSpan.Zero, format);
        }

        var positive = delta > TimeSpan.Zero;
        var abs = positive ? delta : delta.Negate();
        return (positive ? "+" : _minus) + FormatDuration(abs, format) + " " + (positive ? _upArrow : _downArrow);
    }

    /// <summary>Formats a byte delta with a sign and direction arrow, for example "+16.4 KB ↑".</summary>
    public static string FormatDeltaBytes(long delta, ByteUnits units)
    {
        if (delta == 0)
        {
            return "0 B";
        }

        var positive = delta > 0;
        var magnitude = positive ? delta : (delta == long.MinValue ? long.MaxValue : -delta);
        return (positive ? "+" : _minus) + FormatBytes(magnitude, units) + " " + (positive ? _upArrow : _downArrow);
    }

    /// <summary>Formats a count delta with a sign and direction arrow, for example "+3 ↑".</summary>
    public static string FormatDeltaCount(int delta)
    {
        if (delta == 0)
        {
            return "0";
        }

        var positive = delta > 0;
        var magnitude = Math.Abs((long)delta);
        return (positive ? "+" : _minus) + magnitude.ToString("N0", _culture) + " " + (positive ? _upArrow : _downArrow);
    }

    /// <summary>
    /// Formats a percentage delta between two tick values: "+100.5%", "−100%", "+new" when the baseline
    /// is zero, or "0%" when unchanged.
    /// </summary>
    public static string FormatPercentDelta(long baseline, long current)
    {
        if (baseline == 0)
        {
            return current == 0 ? "0%" : "+new";
        }

        if (current == 0)
        {
            return _minus + "100%";
        }

        var percent = (current - baseline) * 100.0 / baseline;
        if (Math.Abs(percent) < 0.05)
        {
            return "0%";
        }

        return (percent > 0 ? "+" : _minus) + Math.Abs(percent).ToString("0.0", _culture) + "%";
    }

    /// <summary>Formats a timestamp count with thousands separators, for example "1,716".</summary>
    public static string FormatCount(long count) => count.ToString("N0", _culture);

    /// <summary>Formats a stopwatch frequency, for example "10,000,000 Hz".</summary>
    public static string FormatFrequency(long hz) => hz.ToString("N0", _culture) + " Hz";

    /// <summary>Formats a raw tick count, for example "101,400".</summary>
    public static string FormatTicks(long ticks) => ticks.ToString("N0", _culture);

    /// <summary>Formats a file size for loading states, for example "64.2 MB".</summary>
    public static string FormatFileSize(long bytes) => FormatBytes(bytes, ByteUnits.Si);

    /// <summary>Formats a "captured" timestamp as "Today HH:mm", "Yesterday HH:mm", "MMM d", or "MMM d, yyyy".</summary>
    public static string FormatCaptured(DateTimeOffset capturedAt, DateTimeOffset now)
    {
        var when = capturedAt.ToLocalTime();
        var today = now.ToLocalTime().Date;
        if (when.Date == today)
        {
            return "Today " + when.ToString("HH:mm", _culture);
        }

        if (when.Date == today.AddDays(-1))
        {
            return "Yesterday " + when.ToString("HH:mm", _culture);
        }

        return when.Year == today.Year
            ? when.ToString("MMM d", _culture)
            : when.ToString("MMM d, yyyy", _culture);
    }

    /// <summary>Formats a plural count, for example "1 open span" or "3 open spans".</summary>
    public static string Plural(int count, string singular, string plural)
        => count.ToString("N0", _culture) + " " + (count == 1 ? singular : plural);
}
