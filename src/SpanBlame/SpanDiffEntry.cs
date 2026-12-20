namespace SpanBlame;

/// <summary>Cost comparison for one span identity between a baseline run and a current run.</summary>
/// <param name="Identity">
/// Span identity: the ancestry path of span names joined with <c>" &gt; "</c>, for example
/// <c>"GET /orders &gt; db.query"</c>.
/// </param>
/// <param name="Baseline">Aggregated cost in the baseline run; all zeros when the identity is absent.</param>
/// <param name="Current">Aggregated cost in the current run; all zeros when the identity is absent.</param>
public sealed record SpanDiffEntry(string Identity, SpanCost Baseline, SpanCost Current)
{
    /// <summary>Change in span count (current minus baseline).</summary>
    public int CountDelta => Current.Count - Baseline.Count;

    /// <summary>Change in total wall-clock duration (current minus baseline). Positive is a regression.</summary>
    public TimeSpan DurationDelta => Current.Duration - Baseline.Duration;

    /// <summary>Change in total attributed CPU time (current minus baseline). Positive is a regression.</summary>
    public TimeSpan CpuTimeDelta => Current.CpuTime - Baseline.CpuTime;

    /// <summary>Change in total attributed allocated bytes (current minus baseline). Positive is a regression.</summary>
    public long AllocatedBytesDelta => Current.AllocatedBytes - Baseline.AllocatedBytes;
}
