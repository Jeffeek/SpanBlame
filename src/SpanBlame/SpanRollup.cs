namespace SpanBlame;

/// <summary>Aggregated cost for all spans sharing a name (a span type).</summary>
/// <param name="Name">Span name.</param>
/// <param name="Count">Number of spans.</param>
/// <param name="TotalDuration">Sum of wall-clock durations.</param>
/// <param name="TotalCpuTime">Sum of attributed CPU time.</param>
/// <param name="TotalAllocatedBytes">Sum of attributed allocated bytes.</param>
public sealed record SpanRollup(
    string Name,
    int Count,
    TimeSpan TotalDuration,
    TimeSpan TotalCpuTime,
    long TotalAllocatedBytes);
