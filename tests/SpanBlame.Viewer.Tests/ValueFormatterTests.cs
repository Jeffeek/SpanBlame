using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class ValueFormatterTests
{
    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(999, "999 B")]
    [InlineData(1000, "1.0 KB")]
    [InlineData(262400, "262.4 KB")]
    [InlineData(304200, "304.2 KB")]
    [InlineData(1500000, "1.5 MB")]
    [InlineData(1250000000, "1.3 GB")]
    public void FormatBytes_Decimal(long bytes, string expected)
        => Assert.Equal(expected, ValueFormatter.FormatBytes(bytes, ByteUnits.Si));

    [Theory]
    [InlineData(1023, "1023 B")]
    [InlineData(1024, "1.0 KiB")]
    [InlineData(1536, "1.5 KiB")]
    [InlineData(1048576, "1.0 MiB")]
    [InlineData(262400, "256.3 KiB")]
    public void FormatBytes_Binary(long bytes, string expected)
        => Assert.Equal(expected, ValueFormatter.FormatBytes(bytes, ByteUnits.Iec));

    [Fact]
    public void FormatBytes_Negative_UsesMinusSign()
        => Assert.Equal("\u22121.5 KB", ValueFormatter.FormatBytes(-1500, ByteUnits.Si));

    [Theory]
    [InlineData(0, "0.00 ms")]
    [InlineData(0.12, "0.12 ms")]
    [InlineData(15.42, "15.42 ms")]
    [InlineData(999.5, "999.50 ms")]
    [InlineData(1410, "1.41 s")]
    public void FormatDuration_Auto(double milliseconds, string expected)
        => Assert.Equal(expected, ValueFormatter.FormatDuration(TimeSpan.FromMilliseconds(milliseconds), DurationFormat.Auto));

    [Theory]
    [InlineData(15.42, "15.42 ms")]
    [InlineData(1410, "1410.00 ms")]
    public void FormatDuration_AlwaysMilliseconds(double milliseconds, string expected)
        => Assert.Equal(expected, ValueFormatter.FormatDuration(TimeSpan.FromMilliseconds(milliseconds), DurationFormat.AlwaysMilliseconds));

    [Fact]
    public void FormatRelative_HasPlusSign()
    {
        Assert.Equal("+0.00 ms", ValueFormatter.FormatRelative(TimeSpan.Zero, DurationFormat.Auto));
        Assert.Equal("+3.18 ms", ValueFormatter.FormatRelative(TimeSpan.FromMilliseconds(3.18), DurationFormat.Auto));
        Assert.Equal("+1.41 s", ValueFormatter.FormatRelative(TimeSpan.FromMilliseconds(1410), DurationFormat.Auto));
        Assert.Equal("+1410.00 ms", ValueFormatter.FormatRelative(TimeSpan.FromMilliseconds(1410), DurationFormat.AlwaysMilliseconds));
    }

    [Fact]
    public void FormatDeltaDuration_UsesSignAndArrow()
    {
        Assert.Equal("+10.19 ms \u2191", ValueFormatter.FormatDeltaDuration(TimeSpan.FromMilliseconds(10.19), DurationFormat.Auto));
        Assert.Equal("\u22120.38 ms \u2193", ValueFormatter.FormatDeltaDuration(TimeSpan.FromMilliseconds(-0.38), DurationFormat.Auto));
        Assert.Equal("0.00 ms", ValueFormatter.FormatDeltaDuration(TimeSpan.Zero, DurationFormat.Auto));
    }

    [Fact]
    public void FormatDeltaBytes_UsesSignAndArrow()
    {
        Assert.Equal("+16.4 KB \u2191", ValueFormatter.FormatDeltaBytes(16400, ByteUnits.Si));
        Assert.Equal("\u221211.6 KB \u2193", ValueFormatter.FormatDeltaBytes(-11600, ByteUnits.Si));
        Assert.Equal("0 B", ValueFormatter.FormatDeltaBytes(0, ByteUnits.Si));
        Assert.Equal("+1.0 KiB \u2191", ValueFormatter.FormatDeltaBytes(1024, ByteUnits.Iec));
    }

    [Fact]
    public void FormatDeltaCount_UsesSignAndArrow()
    {
        Assert.Equal("+3 \u2191", ValueFormatter.FormatDeltaCount(3));
        Assert.Equal("\u22121 \u2193", ValueFormatter.FormatDeltaCount(-1));
        Assert.Equal("0", ValueFormatter.FormatDeltaCount(0));
        Assert.Equal("+1,284 \u2191", ValueFormatter.FormatDeltaCount(1284));
    }

    [Fact]
    public void FormatPercentDelta_HandlesRegressionImprovementAndNew()
    {
        Assert.Equal("+100.5%", ValueFormatter.FormatPercentDelta(101400, 203300));
        Assert.Equal("\u221250.0%", ValueFormatter.FormatPercentDelta(200, 100));
        Assert.Equal("\u2212100%", ValueFormatter.FormatPercentDelta(100, 0));
        Assert.Equal("+new", ValueFormatter.FormatPercentDelta(0, 100));
        Assert.Equal("0%", ValueFormatter.FormatPercentDelta(0, 0));
        Assert.Equal("0%", ValueFormatter.FormatPercentDelta(100, 100));
    }

    [Fact]
    public void FormatCountsAndUnits()
    {
        Assert.Equal("1,716", ValueFormatter.FormatCount(1716));
        Assert.Equal("10,000,000 Hz", ValueFormatter.FormatFrequency(10_000_000));
        Assert.Equal("101,400", ValueFormatter.FormatTicks(101400));
        Assert.Equal("64.2 MB", ValueFormatter.FormatFileSize(64_200_000));
    }

    [Fact]
    public void FormatCaptured_ShowsRelativeDays()
    {
        var now = Local(2025, 12, 20, 15, 0);
        Assert.Equal("Today 13:14", ValueFormatter.FormatCaptured(Local(2025, 12, 20, 13, 14), now));
        Assert.Equal("Yesterday 19:42", ValueFormatter.FormatCaptured(Local(2025, 12, 19, 19, 42), now));
        Assert.Equal("Dec 16", ValueFormatter.FormatCaptured(Local(2025, 12, 16, 9, 0), now));
        Assert.Equal("Dec 16, 2024", ValueFormatter.FormatCaptured(Local(2024, 12, 16, 9, 0), now));
    }

    private static DateTimeOffset Local(int year, int month, int day, int hour, int minute)
        => new(new DateTime(year, month, day, hour, minute, 0, DateTimeKind.Local));

    [Fact]
    public void Plural_MatchesCount()
    {
        Assert.Equal("1 open span", ValueFormatter.Plural(1, "open span", "open spans"));
        Assert.Equal("3 open spans", ValueFormatter.Plural(3, "open span", "open spans"));
    }
}
