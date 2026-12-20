namespace SpanBlame;

/// <summary>Aggregated cost of a group of spans.</summary>
/// <param name="Count">Number of spans.</param>
/// <param name="Duration">Sum of wall-clock durations.</param>
/// <param name="CpuTime">Sum of attributed CPU time.</param>
/// <param name="AllocatedBytes">Sum of attributed allocated bytes.</param>
public readonly record struct SpanCost(
    int Count,
    TimeSpan Duration,
    TimeSpan CpuTime,
    long AllocatedBytes);
