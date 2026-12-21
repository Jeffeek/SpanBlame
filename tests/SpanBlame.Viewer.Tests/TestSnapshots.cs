using System.Text.Json;

namespace SpanBlame.Viewer.Tests;

internal static class TestSnapshots
{
    /// <summary>Stopwatch frequency where one timestamp tick equals one TimeSpan tick (100 ns).</summary>
    public const long Frequency = TimeSpan.TicksPerSecond;

    public sealed record SpanSpec(
        long Id,
        long ParentId,
        string Name,
        string Source = "Web",
        string Kind = "Internal",
        long Start = 0,
        long End = 0,
        long DurationTicks = 0,
        long AllocatedBytes = 0,
        long CpuTimeTicks = 0,
        string? TraceId = null);

    public static SpanBlameSnapshot Create(params SpanSpec[] spans) => Create(Frequency, spans);

    public static SpanBlameSnapshot Create(long frequency, params SpanSpec[] spans)
    {
        var json = JsonSerializer.Serialize(new
        {
            version = 1,
            stopwatchFrequency = frequency,
            spans = spans.Select(s => new
            {
                id = s.Id,
                parentId = s.ParentId,
                name = s.Name,
                source = s.Source,
                kind = s.Kind,
                traceId = s.TraceId,
                spanId = (string?)null,
                startTimestamp = s.Start,
                endTimestamp = s.End,
                durationTicks = s.DurationTicks,
                allocatedBytes = s.AllocatedBytes,
                cpuTimeTicks = s.CpuTimeTicks,
            }),
        });
        return SpanBlameSnapshot.FromJson(json);
    }
}
