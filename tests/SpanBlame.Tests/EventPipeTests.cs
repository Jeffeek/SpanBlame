using System.Diagnostics;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class EventPipeTests
{
    private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
        while (!condition() && Stopwatch.GetTimestamp() < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task AllocationTick_AttributedToActiveSpan()
    {
        using var session = SpanBlameSession.Start();
        using var source = new ActivitySource("SpanBlame.Tests.EventPipe.Allocation");
        var ct = TestContext.Current.CancellationToken;

        using (source.StartActivity("alloc"))
        {
            await Task.Run(() =>
            {
                var buffer = new byte[8 * 1024 * 1024];
                Array.Fill(buffer, (byte)1);
                GC.KeepAlive(buffer);
            }, ct);

            await WaitUntil(() => session.GetSpans().Single().AllocatedBytes > 0, TimeSpan.FromSeconds(10));
        }

        var span = Assert.Single(session.GetSpans());
        Assert.True(span.AllocatedBytes > 0, $"expected allocation bytes > 0, got {span.AllocatedBytes}");
    }

    [Fact]
    public async Task CpuSample_AttributedToActiveSpan()
    {
        using var session = SpanBlameSession.Start();
        using var source = new ActivitySource("SpanBlame.Tests.EventPipe.Cpu");
        var ct = TestContext.Current.CancellationToken;

        using (source.StartActivity("cpu"))
        {
            await Task.Run(() =>
            {
                var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
                while (Stopwatch.GetTimestamp() < until)
                {
                    Thread.SpinWait(1000);
                }
            }, ct);

            await WaitUntil(() => session.GetSpans().Single().CpuTicks > 0, TimeSpan.FromSeconds(10));
        }

        var span = Assert.Single(session.GetSpans());
        Assert.True(span.CpuTicks > 0, $"expected cpu ticks > 0, got {span.CpuTicks}");
    }

    [Fact]
    public async Task Dispose_DrainsBufferedEventsIntoSnapshot()
    {
        var session = SpanBlameSession.Start();
        using (session)
        {
            using var source = new ActivitySource("SpanBlame.Tests.EventPipe.Drain");
            using (source.StartActivity("work"))
            {
                await Task.Run(() =>
                {
                    var buffer = new byte[8 * 1024 * 1024];
                    Array.Fill(buffer, (byte)1);
                    GC.KeepAlive(buffer);

                    var until = Stopwatch.GetTimestamp() + Stopwatch.Frequency / 4;
                    while (Stopwatch.GetTimestamp() < until)
                    {
                        Thread.SpinWait(1000);
                    }
                }, TestContext.Current.CancellationToken);
            }
        }

        var span = Assert.Single(session.GetSpans());
        Assert.True(span.AllocatedBytes > 0, $"expected allocation bytes > 0, got {span.AllocatedBytes}");
        Assert.True(span.CpuTicks > 0, $"expected cpu ticks > 0, got {span.CpuTicks}");
    }
}
