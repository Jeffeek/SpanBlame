using System.Diagnostics;
using SpanBlame.Internal;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class AttributionTests
{

    private static void AllocateOnCurrentThread(SpanBlameSession session, long bytes)
        => session.RecordAllocation(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), bytes);

    private static void CpuSampleOnCurrentThread(SpanBlameSession session, long ticks)
        => session.RecordCpuSample(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), ticks);

    [Fact]
    public void SameThread_AllocationAttributedToCurrentSpan()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.SameThread");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            AllocateOnCurrentThread(session, 4096);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(4096, span.AllocatedBytes);
    }

    [Fact]
    public async Task AsyncHop_AllocationAttributedToSpan()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Hop");
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            await Task.Run(() => AllocateOnCurrentThread(session, 2048), ct);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(2048, span.AllocatedBytes);
    }

    [Fact]
    public async Task AfterYield_ContinuationOnOtherThread_AttributedToSameSpan()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Yield");
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            await Task.Yield();
            AllocateOnCurrentThread(session, 512);
            await Task.Delay(5, ct);
            AllocateOnCurrentThread(session, 256);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(768, span.AllocatedBytes);
    }

    [Fact]
    public async Task NestedSpanInAsyncFlow_AttributesToInnermost()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.NestedAsync");
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("root"))
        {
            await Task.Run(() =>
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                using (source.StartActivity("child"))
                {
                    AllocateOnCurrentThread(session, 100);
                }

                AllocateOnCurrentThread(session, 10);
            }, ct);
        }

        var spans = session.GetSpans();
        Assert.Equal(100, Assert.Single(spans, s => s.Name == "child").AllocatedBytes);
        Assert.Equal(10, Assert.Single(spans, s => s.Name == "root").AllocatedBytes);
    }

    [Fact]
    public void AfterSpanStopped_AllocationUnattributed()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Stopped");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            AllocateOnCurrentThread(session, 1024);
        }

        AllocateOnCurrentThread(session, 999_999);

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(1024, span.AllocatedBytes);
    }

    [Fact]
    public async Task ParallelSpans_DoNotCrossContaminate()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Parallel");
        var ct = TestContext.Current.CancellationToken;

        Task Run(long bytes, string name) => Task.Run(async () =>
        {
            using var activity = source.StartActivity(name);
            await Task.Yield();
            AllocateOnCurrentThread(session, bytes);
        }, ct);

        await Task.WhenAll(Run(1000, "a"), Run(2000, "b"), Run(3000, "c"));

        var spans = session.GetSpans();
        Assert.Equal(1000, Assert.Single(spans, s => s.Name == "a").AllocatedBytes);
        Assert.Equal(2000, Assert.Single(spans, s => s.Name == "b").AllocatedBytes);
        Assert.Equal(3000, Assert.Single(spans, s => s.Name == "c").AllocatedBytes);
    }

    [Fact]
    public void TimestampBeforeAnySpan_Unattributed()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Early");

        var before = Stopwatch.GetTimestamp();
        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            session.RecordAllocation(OsThread.GetCurrentThreadId(), before, 777);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(0, span.AllocatedBytes);
    }

    [Fact]
    public void OutOfOrderStop_DoesNotAttributeToStoppedSpan()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.OutOfOrder");

        // ReSharper disable once ExplicitCallerInfoArgument
        var outer = source.StartActivity("outer");
        // ReSharper disable once ExplicitCallerInfoArgument
        var inner = source.StartActivity("inner");
        outer!.Stop();
        inner!.Stop();

        AllocateOnCurrentThread(session, 123);

        var spans = session.GetSpans();
        Assert.Equal(0, Assert.Single(spans, s => s.Name == "outer").AllocatedBytes);
        Assert.Equal(0, Assert.Single(spans, s => s.Name == "inner").AllocatedBytes);
    }

    [Fact]
    public async Task MultipleAsyncHops_AllocationsAccumulateOnSameSpan()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.MultiHop");
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            await Task.Run(() => AllocateOnCurrentThread(session, 100), ct);
            await Task.Yield();
            AllocateOnCurrentThread(session, 200);
            await Task.Delay(5, ct);
            await Task.Run(() => AllocateOnCurrentThread(session, 300), ct);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(600, span.AllocatedBytes);
    }

    [Fact]
    public void ExceptionInsideSpan_StillCompletesAndAttributes()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Exception");

        try
        {
            // ReSharper disable once ExplicitCallerInfoArgument
            using (source.StartActivity("work"))
            {
                AllocateOnCurrentThread(session, 128);
                throw new InvalidOperationException("boom");
            }
        }
        catch (InvalidOperationException)
        {
            // The span must still be completed and keep its attributed cost.
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(128, span.AllocatedBytes);
        Assert.True(span.EndTimestamp >= span.StartTimestamp);
    }

    [Fact]
    public void CpuTime_IsDerivedFromAttributedTicks()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.CpuTime");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            CpuSampleOnCurrentThread(session, Stopwatch.Frequency / 100);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(TimeSpan.FromMilliseconds(10), span.CpuTime);
    }

    [Fact]
    public async Task CpuSamples_AttributedAcrossHop()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Attribution.Cpu");
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            await Task.Run(() => CpuSampleOnCurrentThread(session, 100), ct);
            CpuSampleOnCurrentThread(session, 50);
        }

        var span = Assert.Single(session.GetSpans());
        Assert.Equal(150, span.CpuTicks);
    }
}
