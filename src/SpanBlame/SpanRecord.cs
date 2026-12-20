using System.Diagnostics;

namespace SpanBlame;

/// <summary>
/// One captured <see cref="Activity"/> span and the cost attributed to it.
/// </summary>
public sealed class SpanRecord
{
    private long _allocatedBytes;
    private long _cpuTicks;

    internal SpanRecord(long id, Activity activity, long parentId, long startTimestamp)
    {
        Id = id;
        Name = activity.DisplayName;
        Source = activity.Source.Name;
        Kind = activity.Kind;
        TraceId = activity.TraceId;
        SpanId = activity.SpanId;
        ParentId = parentId;
        StartTimestamp = startTimestamp;
    }

    internal SpanRecord(
        long id,
        string name,
        string source,
        ActivityKind kind,
        ActivityTraceId traceId,
        ActivitySpanId spanId,
        long parentId,
        long startTimestamp,
        long endTimestamp,
        TimeSpan duration,
        long allocatedBytes,
        long cpuTicks)
    {
        Id = id;
        Name = name;
        Source = source;
        Kind = kind;
        TraceId = traceId;
        SpanId = spanId;
        ParentId = parentId;
        StartTimestamp = startTimestamp;
        EndTimestamp = endTimestamp;
        Duration = duration;
        _allocatedBytes = allocatedBytes;
        _cpuTicks = cpuTicks;
    }

    /// <summary>Ledger-assigned identity of the span (unique within a session).</summary>
    public long Id { get; }

    /// <summary>Display name of the activity.</summary>
    public string Name { get; }

    /// <summary>Name of the <see cref="ActivitySource"/> that produced the activity.</summary>
    public string Source { get; }

    /// <summary>Activity kind.</summary>
    public ActivityKind Kind { get; }

    /// <summary>W3C trace id of the activity.</summary>
    public ActivityTraceId TraceId { get; }

    /// <summary>W3C span id of the activity.</summary>
    public ActivitySpanId SpanId { get; }

    /// <summary>Ledger id of the enclosing span, or 0 when there is none.</summary>
    public long ParentId { get; }

    /// <summary>Start timestamp from <see cref="Stopwatch.GetTimestamp"/>.</summary>
    public long StartTimestamp { get; }

    /// <summary>Stop timestamp from <see cref="Stopwatch.GetTimestamp"/>.</summary>
    public long EndTimestamp { get; internal set; }

    /// <summary>Wall-clock duration measured with the monotonic timestamp clock.</summary>
    public TimeSpan Duration { get; internal set; }

    /// <summary>Bytes allocated on threads while this span was the active span.</summary>
    public long AllocatedBytes => Interlocked.Read(ref _allocatedBytes);

    /// <summary>CPU sample ticks attributed to this span.</summary>
    public long CpuTicks => Interlocked.Read(ref _cpuTicks);

    /// <summary>CPU time attributed to this span (derived from <see cref="CpuTicks"/>).</summary>
    public TimeSpan CpuTime => TimeSpan.FromSeconds((double)CpuTicks / Stopwatch.Frequency);

    internal void AddAllocatedBytes(long bytes) => Interlocked.Add(ref _allocatedBytes, bytes);

    internal void AddCpuTicks(long ticks) => Interlocked.Add(ref _cpuTicks, ticks);

    internal SpanRecord Copy() => new(
        Id,
        Name,
        Source,
        Kind,
        TraceId,
        SpanId,
        ParentId,
        StartTimestamp,
        EndTimestamp,
        Duration,
        AllocatedBytes,
        CpuTicks);
}
