namespace SpanBlame;

/// <summary>Cost dimension used to rank spans.</summary>
public enum SpanCostMetric
{
    /// <summary>Wall-clock duration.</summary>
    Duration,

    /// <summary>Attributed CPU time.</summary>
    CpuTime,

    /// <summary>Attributed allocated bytes.</summary>
    AllocatedBytes,
}
