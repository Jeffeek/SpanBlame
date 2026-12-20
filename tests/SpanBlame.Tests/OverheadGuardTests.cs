using System.Diagnostics;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class OverheadGuardTests
{
    private static SpanBlameOptions SpansOnly(double? maxOverheadPercent) => new()
    {
        CaptureAllocations = false,
        CaptureCpuSamples = false,
        MaxOverheadPercent = maxOverheadPercent,
    };

    [Fact]
    public void BeforeSessionStarted_NothingIsCaptured()
    {
        var activity = new Activity("before").Start();
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);

        Assert.Empty(session.GetSpans());

        activity.Stop();
        Assert.Empty(session.GetSpans());
    }

    [Fact]
    public void DisabledByDefault_ReportsNoSelfOverheadAndDoesNotTrip()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Overhead.Disabled");

        using (source.StartActivity("work"))
        {
        }

        Assert.Equal(TimeSpan.Zero, session.SelfOverhead);
        Assert.False(session.OverheadBudgetExceeded);
    }

    [Fact]
    public void Enabled_MeasuresSelfOverhead()
    {
        using var session = SpanBlameSession.Start(SpansOnly(100));
        using var source = new ActivitySource("SpanBlame.Tests.Overhead.Measured");

        using (source.StartActivity("work"))
        {
        }

        Assert.True(session.SelfOverhead > TimeSpan.Zero, $"expected self overhead > 0, got {session.SelfOverhead}");
        Assert.False(session.OverheadBudgetExceeded);
    }

    [Fact]
    public async Task ExceededBudget_StopsCapture()
    {
        using var session = SpanBlameSession.Start(SpansOnly(0));
        using var source = new ActivitySource("SpanBlame.Tests.Overhead.Trip");
        var ct = TestContext.Current.CancellationToken;

        var deadline = Stopwatch.GetTimestamp() + Stopwatch.Frequency;
        using (source.StartActivity("work"))
        {
            while (!session.OverheadBudgetExceeded && Stopwatch.GetTimestamp() < deadline)
            {
                using (source.StartActivity("iteration"))
                {
                }

                await Task.Yield();
            }
        }

        Assert.True(session.OverheadBudgetExceeded);

        var captured = session.GetSpans().Count;
        using (source.StartActivity("after"))
        {
        }

        Assert.Equal(captured, session.GetSpans().Count);
        Assert.DoesNotContain(session.GetSpans(), s => s.Name == "after");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void InvalidBudget_Throws(double maxOverheadPercent)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SpanBlameSession.Start(SpansOnly(maxOverheadPercent)));
    }
}
