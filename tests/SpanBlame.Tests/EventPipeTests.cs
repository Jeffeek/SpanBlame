using System.Diagnostics;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class EventPipeTests
{
    private const string _allocationSource = "SpanBlame.Tests.EventPipe.Allocation";
    private const string _cpuSource = "SpanBlame.Tests.EventPipe.Cpu";
    private const string _drainSource = "SpanBlame.Tests.EventPipe.Drain";

    private static async Task WaitUntil(Func<bool> condition, TimeSpan timeout)
    {
        var deadline = Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
        while (!condition() && Stopwatch.GetTimestamp() < deadline)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    // A session listens to every ActivitySource in the process, so unrelated spans can land in the
    // ledger. Filter to the source this test owns.
    private static List<SpanRecord> OwnSpans(SpanBlameSession session, string source)
        => [.. session.GetSpans().Where(s => s.Source == source)];

    [Fact]
    public async Task AllocationTick_AttributedToActiveSpan()
    {
        using var session = SpanBlameSession.Start();
        using var source = new ActivitySource(_allocationSource);
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("alloc"))
        {
            await Task.Run(() =>
            {
                var buffer = new byte[8 * 1024 * 1024];
                Array.Fill(buffer, (byte)1);
                GC.KeepAlive(buffer);
            }, ct);

            await WaitUntil(() => OwnSpans(session, _allocationSource).Single().AllocatedBytes > 0, TimeSpan.FromSeconds(10));
        }

        var span = Assert.Single(OwnSpans(session, _allocationSource));
        Assert.True(span.AllocatedBytes > 0, $"expected allocation bytes > 0, got {span.AllocatedBytes}");
    }

    [Fact]
    public async Task CpuSample_AttributedToActiveSpan()
    {
        using var session = SpanBlameSession.Start();
        using var source = new ActivitySource(_cpuSource);
        var ct = TestContext.Current.CancellationToken;

        // ReSharper disable once ExplicitCallerInfoArgument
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

            await WaitUntil(() => OwnSpans(session, _cpuSource).Single().CpuTicks > 0, TimeSpan.FromSeconds(10));
        }

        var span = Assert.Single(OwnSpans(session, _cpuSource));
        Assert.True(span.CpuTicks > 0, $"expected cpu ticks > 0, got {span.CpuTicks}");
    }

    [Fact]
    public async Task Dispose_DrainsBufferedEventsIntoSnapshot()
    {
        var session = SpanBlameSession.Start();
        using (session)
        {
            using var source = new ActivitySource(_drainSource);
            // ReSharper disable once ExplicitCallerInfoArgument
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

        var span = Assert.Single(OwnSpans(session, _drainSource));
        Assert.True(span.AllocatedBytes > 0, $"expected allocation bytes > 0, got {span.AllocatedBytes}");
        Assert.True(span.CpuTicks > 0, $"expected cpu ticks > 0, got {span.CpuTicks}");
    }
}
