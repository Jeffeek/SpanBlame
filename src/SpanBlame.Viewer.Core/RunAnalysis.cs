using System.Diagnostics;

namespace SpanBlame.Viewer.Core;

public sealed record RunSummary(
    int SpanCount,
    TimeSpan TotalDuration,
    TimeSpan TotalCpuTime,
    long TotalAllocatedBytes,
    long StopwatchFrequency,
    int OpenSpanCount,
    int MissingParentCount,
    int CycleSpanCount,
    long EarliestStartTimestamp
)
{
    /// <summary>Spans that reference a missing parent or belong to a cycle.</summary>
    public int HierarchyWarningCount => MissingParentCount + CycleSpanCount;

    public bool IsEmpty => SpanCount == 0;
}

/// <summary>One span as laid out in the timeline and tables: depth is relative to the visible roots.</summary>
public sealed record TimelineRow(SpanRecord Span, int Depth, int ChildCount, bool IsAffected)
{
    public bool IsOpen => Span.EndTimestamp == 0;
}

/// <summary>A half-open time window relative to the run's earliest start.</summary>
public readonly record struct TimeRange(TimeSpan Start, TimeSpan End)
{
    public bool Overlaps(TimeSpan spanStart, TimeSpan spanEnd) => spanStart <= End && spanEnd >= Start;
}

/// <summary>Aggregated cost for all spans sharing a name.</summary>
public sealed record RollupRow(
    string Name,
    int Count,
    TimeSpan TotalDuration,
    TimeSpan TotalCpuTime,
    long TotalAllocatedBytes,
    int OpenCount)
{
    public bool HasOpenSpans => OpenCount > 0;
}

/// <summary>Criteria narrowing the timeline and tables of a run.</summary>
public sealed record SpanFilter(
    string Query = "",
    ActivityKind? Kind = null,
    long? SubtreeRootId = null,
    TimeRange? Range = null,
    bool OpenOnly = false,
    bool AffectedOnly = false)
{
    public static SpanFilter Empty { get; } = new();

    public bool IsActive => ActiveCount > 0;

    public int ActiveCount
    {
        get
        {
            var count = 0;
            if (!string.IsNullOrWhiteSpace(Query))
            {
                count++;
            }

            if (Kind is not null)
            {
                count++;
            }

            if (SubtreeRootId is not null)
            {
                count++;
            }

            if (Range is not null)
            {
                count++;
            }

            if (OpenOnly)
            {
                count++;
            }

            if (AffectedOnly)
            {
                count++;
            }

            return count;
        }
    }
}

/// <summary>The spans visible after applying a <see cref="SpanFilter"/>, with rollups computed over them.</summary>
public sealed class FilteredView
{
    public static FilteredView Empty { get; } = new([], [], []);

    public FilteredView(IReadOnlyList<TimelineRow> rows, IReadOnlyList<SpanRecord> spans, IReadOnlyList<RollupRow> rollups)
    {
        Rows = rows;
        Spans = spans;
        Rollups = rollups;
    }

    public IReadOnlyList<TimelineRow> Rows { get; }

    public IReadOnlyList<SpanRecord> Spans { get; }

    public IReadOnlyList<RollupRow> Rollups { get; }

    public IReadOnlyList<SpanRecord> GetTopConsumers(SpanCostMetric metric, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0 || Spans.Count == 0)
        {
            return [];
        }

        IEnumerable<SpanRecord> ordered = metric switch
        {
            SpanCostMetric.Duration => Spans.OrderByDescending(static s => s.Duration).ThenBy(static s => s.Id),
            SpanCostMetric.CpuTime => Spans.OrderByDescending(static s => s.CpuTime).ThenBy(static s => s.Id),
            SpanCostMetric.AllocatedBytes => Spans.OrderByDescending(static s => s.AllocatedBytes).ThenBy(static s => s.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unknown cost metric."),
        };
        return [.. ordered.Take(count)];
    }
}

/// <summary>
/// Hierarchy, summary, and filtering for one captured snapshot. Safe against missing parents and
/// parent cycles: affected spans are shown at root level and counted in the hierarchy warning.
/// </summary>
public sealed class RunAnalysis
{
    private readonly Dictionary<long, SpanRecord> _byId;
    private readonly Dictionary<long, long> _effectiveParent;
    private readonly Dictionary<long, List<SpanRecord>> _children;
    private readonly HashSet<long> _affected;

    private RunAnalysis(
        SpanBlameSnapshot snapshot,
        RunSummary summary,
        IReadOnlyList<TimelineRow> rows,
        Dictionary<long, SpanRecord> byId,
        Dictionary<long, long> effectiveParent,
        Dictionary<long, List<SpanRecord>> children,
        HashSet<long> affected)
    {
        Snapshot = snapshot;
        Summary = summary;
        Rows = rows;
        _byId = byId;
        _effectiveParent = effectiveParent;
        _children = children;
        _affected = affected;
    }

    public SpanBlameSnapshot Snapshot { get; }

    public RunSummary Summary { get; }

    /// <summary>All spans in depth-first tree order; siblings are ordered by start timestamp then id.</summary>
    public IReadOnlyList<TimelineRow> Rows { get; }

    public IReadOnlySet<long> AffectedSpanIds => _affected;

    public static RunAnalysis Create(SpanBlameSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var spans = snapshot.Spans;
        var byId = new Dictionary<long, SpanRecord>(spans.Count);
        foreach (var span in spans)
        {
            byId[span.Id] = span;
        }

        var missing = new HashSet<long>();
        foreach (var span in spans)
        {
            if (span.ParentId != 0 && span.ParentId != span.Id && !byId.ContainsKey(span.ParentId))
            {
                missing.Add(span.Id);
            }
        }

        var cycle = FindCycleMembers(spans, byId);
        var affected = new HashSet<long>(missing);
        affected.UnionWith(cycle);

        var effectiveParent = new Dictionary<long, long>(spans.Count);
        var children = new Dictionary<long, List<SpanRecord>>();
        var roots = new List<SpanRecord>();
        foreach (var span in spans)
        {
            var parentId = affected.Contains(span.Id) ? 0 : span.ParentId;
            effectiveParent[span.Id] = parentId;
            if (parentId == 0)
            {
                roots.Add(span);
            }
            else
            {
                if (!children.TryGetValue(parentId, out var siblings))
                {
                    siblings = [];
                    children[parentId] = siblings;
                }

                siblings.Add(span);
            }
        }

        Comparison<SpanRecord> byStart = static (a, b) =>
        {
            var byTime = a.StartTimestamp.CompareTo(b.StartTimestamp);
            return byTime != 0 ? byTime : a.Id.CompareTo(b.Id);
        };
        roots.Sort(byStart);
        foreach (var siblings in children.Values)
        {
            siblings.Sort(byStart);
        }

        var rows = new List<TimelineRow>(spans.Count);
        var stack = new Stack<(SpanRecord Span, int Depth)>();
        for (var i = roots.Count - 1; i >= 0; i--)
        {
            stack.Push((roots[i], 0));
        }

        var visited = new HashSet<long>();
        while (stack.Count > 0)
        {
            var (span, depth) = stack.Pop();
            if (!visited.Add(span.Id))
            {
                continue;
            }

            var hasChildren = children.TryGetValue(span.Id, out var kids) && kids.Count > 0;
            rows.Add(new TimelineRow(span, depth, hasChildren ? kids!.Count : 0, affected.Contains(span.Id)));
            if (hasChildren)
            {
                for (var i = kids!.Count - 1; i >= 0; i--)
                {
                    stack.Push((kids[i], depth + 1));
                }
            }
        }

        var summary = ComputeSummary(snapshot, missing.Count, cycle.Count);
        return new RunAnalysis(snapshot, summary, rows, byId, effectiveParent, children, affected);
    }

    /// <summary>Start of the span relative to the earliest span start in the run.</summary>
    public TimeSpan RelativeStart(SpanRecord span)
    {
        ArgumentNullException.ThrowIfNull(span);
        return TimestampToRelative(span.StartTimestamp);
    }

    /// <summary>
    /// End of the span relative to the earliest span start. Open spans extend to the end of the run.
    /// </summary>
    public TimeSpan RelativeEnd(SpanRecord span)
    {
        ArgumentNullException.ThrowIfNull(span);
        if (span.EndTimestamp == 0)
        {
            var start = RelativeStart(span);
            return start > Summary.TotalDuration ? start : Summary.TotalDuration;
        }

        return RelativeStart(span) + span.Duration;
    }

    public FilteredView Apply(SpanFilter filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        HashSet<long>? scope = null;
        if (filter.SubtreeRootId is { } rootId)
        {
            if (!_byId.TryGetValue(rootId, out var root))
            {
                return FilteredView.Empty;
            }

            scope = CollectSubtree(root);
        }

        var query = filter.Query?.Trim() ?? string.Empty;
        var included = new HashSet<long>();
        foreach (var row in Rows)
        {
            if (scope is not null && !scope.Contains(row.Span.Id))
            {
                continue;
            }

            if (Matches(row, filter, query))
            {
                included.Add(row.Span.Id);
            }
        }

        if (included.Count == 0)
        {
            return FilteredView.Empty;
        }

        var rows = new List<TimelineRow>(included.Count);
        var spans = new List<SpanRecord>(included.Count);
        foreach (var row in Rows)
        {
            if (!included.Contains(row.Span.Id))
            {
                continue;
            }

            var span = row.Span;
            var depth = 0;
            var parent = _effectiveParent[span.Id];
            while (parent != 0 && included.Contains(parent))
            {
                depth++;
                parent = _effectiveParent[parent];
            }

            var childCount = 0;
            if (_children.TryGetValue(span.Id, out var kids))
            {
                foreach (var child in kids)
                {
                    if (included.Contains(child.Id))
                    {
                        childCount++;
                    }
                }
            }

            rows.Add(new TimelineRow(span, depth, childCount, row.IsAffected));
            spans.Add(span);
        }

        return new FilteredView(rows, spans, BuildRollups(spans));
    }

    private bool Matches(TimelineRow row, SpanFilter filter, string query)
    {
        var span = row.Span;
        if (filter.Kind is { } kind && span.Kind != kind)
        {
            return false;
        }

        if (filter.OpenOnly && span.EndTimestamp != 0)
        {
            return false;
        }

        if (filter.AffectedOnly && !row.IsAffected)
        {
            return false;
        }

        if (query.Length > 0)
        {
            if (!span.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !span.Source.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !TraceIdHex(span).Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        if (filter.Range is { } range)
        {
            var start = RelativeStart(span);
            var end = RelativeEnd(span);
            if (!range.Overlaps(start, end))
            {
                return false;
            }
        }

        return true;
    }

    private static string TraceIdHex(SpanRecord span)
        => span.TraceId == default ? string.Empty : span.TraceId.ToHexString();

    private HashSet<long> CollectSubtree(SpanRecord root)
    {
        var result = new HashSet<long>();
        var stack = new Stack<SpanRecord>();
        stack.Push(root);
        while (stack.Count > 0)
        {
            var span = stack.Pop();
            if (!result.Add(span.Id))
            {
                continue;
            }

            if (_children.TryGetValue(span.Id, out var kids))
            {
                foreach (var child in kids)
                {
                    stack.Push(child);
                }
            }
        }

        return result;
    }

    private static List<RollupRow> BuildRollups(List<SpanRecord> spans)
    {
        var groups = new Dictionary<string, (int Count, long DurationTicks, long CpuTicks, long Allocated, int Open)>(StringComparer.Ordinal);
        foreach (var span in spans)
        {
            groups.TryGetValue(span.Name, out var acc);
            acc.Count++;
            if (span.EndTimestamp != 0)
            {
                acc.DurationTicks += span.Duration.Ticks;
            }
            else
            {
                acc.Open++;
            }

            acc.CpuTicks += span.CpuTime.Ticks;
            acc.Allocated += span.AllocatedBytes;
            groups[span.Name] = acc;
        }

        return
        [
            .. groups
                .Select(static pair => new RollupRow(
                    pair.Key,
                    pair.Value.Count,
                    TimeSpan.FromTicks(pair.Value.DurationTicks),
                    TimeSpan.FromTicks(pair.Value.CpuTicks),
                    pair.Value.Allocated,
                    pair.Value.Open))
                .OrderByDescending(static r => r.TotalDuration)
                .ThenBy(static r => r.Name, StringComparer.Ordinal),
        ];
    }

    private TimeSpan TimestampToRelative(long timestamp)
    {
        var frequency = Snapshot.StopwatchFrequency;
        if (frequency <= 0)
        {
            return TimeSpan.Zero;
        }

        var delta = timestamp - Summary.EarliestStartTimestamp;
        return TimeSpan.FromTicks((long)Math.Round(delta * (double)TimeSpan.TicksPerSecond / frequency));
    }

    private static RunSummary ComputeSummary(SpanBlameSnapshot snapshot, int missingParentCount, int cycleSpanCount)
    {
        var spans = snapshot.Spans;
        if (spans.Count == 0)
        {
            return new RunSummary(0, TimeSpan.Zero, TimeSpan.Zero, 0, snapshot.StopwatchFrequency, 0, 0, 0, 0);
        }

        var earliest = long.MaxValue;
        var latestEnd = long.MinValue;
        long cpuTicks = 0;
        long allocated = 0;
        var open = 0;
        foreach (var span in spans)
        {
            if (span.StartTimestamp < earliest)
            {
                earliest = span.StartTimestamp;
            }

            if (span.EndTimestamp != 0)
            {
                if (span.EndTimestamp > latestEnd)
                {
                    latestEnd = span.EndTimestamp;
                }
            }
            else
            {
                open++;
            }

            cpuTicks += span.CpuTime.Ticks;
            allocated += span.AllocatedBytes;
        }

        if (latestEnd == long.MinValue || latestEnd < earliest)
        {
            latestEnd = earliest;
        }

        var frequency = snapshot.StopwatchFrequency;
        var totalDuration = frequency > 0 && latestEnd > earliest
            ? TimeSpan.FromTicks((long)Math.Round((latestEnd - earliest) * (double)TimeSpan.TicksPerSecond / frequency))
            : TimeSpan.Zero;

        return new RunSummary(
            spans.Count,
            totalDuration,
            TimeSpan.FromTicks(cpuTicks),
            allocated,
            frequency,
            open,
            missingParentCount,
            cycleSpanCount,
            earliest);
    }

    private static HashSet<long> FindCycleMembers(IReadOnlyList<SpanRecord> spans, Dictionary<long, SpanRecord> byId)
    {
        var cycle = new HashSet<long>();
        var done = new HashSet<long>();
        foreach (var span in spans)
        {
            if (done.Contains(span.Id))
            {
                continue;
            }

            var path = new List<long>();
            var index = new Dictionary<long, int>();
            var current = span;
            while (true)
            {
                if (index.TryGetValue(current.Id, out var start))
                {
                    for (var i = start; i < path.Count; i++)
                    {
                        cycle.Add(path[i]);
                    }

                    break;
                }

                if (done.Contains(current.Id))
                {
                    break;
                }

                index[current.Id] = path.Count;
                path.Add(current.Id);
                if (current.ParentId == 0 || !byId.TryGetValue(current.ParentId, out var parent))
                {
                    break;
                }

                current = parent;
            }

            foreach (var id in path)
            {
                done.Add(id);
            }
        }

        return cycle;
    }
}
