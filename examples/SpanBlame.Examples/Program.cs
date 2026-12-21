using System.Diagnostics;
using SpanBlame;

var baseline = await CaptureAsync(workDelayMs: 5);
var current = await CaptureAsync(workDelayMs: 15);

Console.WriteLine("Top consumers (current run, by duration):");
foreach (var span in current.GetTopConsumers(SpanCostMetric.Duration, 3))
{
    Console.WriteLine($"  {span.Name,-14} {span.Duration.TotalMilliseconds,8:F1} ms {span.AllocatedBytes,10:N0} B {span.CpuTime.TotalMilliseconds,7:F1} ms cpu");
}

Console.WriteLine();
Console.WriteLine("Rollups (current run, by span name):");
foreach (var rollup in current.GetRollups())
{
    Console.WriteLine($"  {rollup.Name,-14} x{rollup.Count,-3} {rollup.TotalDuration.TotalMilliseconds,8:F1} ms {rollup.TotalAllocatedBytes,10:N0} B");
}

Console.WriteLine();
var request = current.Spans.Single(span => span.Name == "GET /orders");
Console.WriteLine($"Subtree of GET /orders: {current.GetSubtree(request.Id).Count} spans");
Console.WriteLine($"db.query spans in range: {current.FindInTimeRange(request.StartTimestamp, request.EndTimestamp).Count}");

Console.WriteLine();
Console.WriteLine("Diff baseline -> current:");
foreach (var entry in SpanBlameDiff.Compare(baseline, current).Entries)
{
    Console.WriteLine($"  {entry.Identity,-28} {entry.DurationDelta.TotalMilliseconds,+8:F1} ms {entry.AllocatedBytesDelta,+10:N0} B {entry.CpuTimeDelta.TotalMilliseconds,+7:F1} ms cpu");
}

var json = current.ToJson();
var reloaded = SpanBlameSnapshot.FromJson(json);
Console.WriteLine();
Console.WriteLine($"Serialized current run: {json.Length:N0} chars, {reloaded.Spans.Count} spans reloaded.");

static async Task<SpanBlameSnapshot> CaptureAsync(int workDelayMs)
{
    var session = SpanBlameSession.Start(new SpanBlameOptions { MaxOverheadPercent = 5 });
    using (session)
    {
        using var source = new ActivitySource("SpanBlame.Examples");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("GET /orders", ActivityKind.Server))
        {
            await Task.Run(async () =>
            {
                // ReSharper disable once ExplicitCallerInfoArgument
                using (source.StartActivity("db.query"))
                {
                    var buffer = new byte[256 * 1024];
                    GC.KeepAlive(buffer);

                    var spinUntil = Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 5 / 1000);
                    while (Stopwatch.GetTimestamp() < spinUntil)
                    {
                        Thread.SpinWait(1000);
                    }

                    await Task.Delay(workDelayMs);
                }
            });

            await Task.Yield();
        }
    }

    // Disposing the session stops EventPipe and drains buffered events before the snapshot is taken.
    return session.GetSnapshot();
}
