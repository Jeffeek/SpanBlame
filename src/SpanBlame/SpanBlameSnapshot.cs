using System.Diagnostics;
using System.Text.Json;
using SpanBlame.Internal;

namespace SpanBlame;

/// <summary>
/// Point-in-time snapshot of the spans captured in a run, with query helpers and JSON round-tripping.
/// </summary>
public sealed class SpanBlameSnapshot
{
    private const int _currentVersion = 1;
    private readonly Dictionary<long, SpanRecord> _byId;

    internal SpanBlameSnapshot(IReadOnlyList<SpanRecord> spans, long stopwatchFrequency)
    {
        Spans = [.. spans.OrderBy(static s => s.Id)];
        StopwatchFrequency = stopwatchFrequency;
        _byId = new Dictionary<long, SpanRecord>(Spans.Count);
        foreach (var span in Spans)
        {
            _byId[span.Id] = span;
        }
    }

    /// <summary>Captured spans, ordered by <see cref="SpanRecord.Id"/>.</summary>
    public IReadOnlyList<SpanRecord> Spans { get; }

    /// <summary>
    /// <see cref="Stopwatch.Frequency"/> of the process that captured the run.
    /// <see cref="SpanRecord.StartTimestamp"/> and <see cref="SpanRecord.EndTimestamp"/> are in this
    /// tick domain, while <see cref="SpanRecord.Duration"/> and <see cref="SpanRecord.CpuTime"/> are
    /// portable across machines.
    /// </summary>
    public long StopwatchFrequency { get; }

    /// <summary>Returns spans whose name equals <paramref name="name"/> (ordinal comparison), ordered by id.</summary>
    public IReadOnlyList<SpanRecord> FindByName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return [.. Spans.Where(s => string.Equals(s.Name, name, StringComparison.Ordinal))];
    }

    /// <summary>
    /// Returns spans whose interval overlaps [<paramref name="startTimestamp"/>, <paramref name="endTimestamp"/>],
    /// ordered by id. A span that has not completed yet (<see cref="SpanRecord.EndTimestamp"/> is 0)
    /// overlaps any range that starts before it ends.
    /// </summary>
    public IReadOnlyList<SpanRecord> FindInTimeRange(long startTimestamp, long endTimestamp)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(startTimestamp, endTimestamp);
        return
        [
            .. Spans.Where(s => s.StartTimestamp <= endTimestamp
                && (s.EndTimestamp == 0 || s.EndTimestamp >= startTimestamp)),
        ];
    }

    /// <summary>Returns the span with <paramref name="spanId"/> and all of its descendants, ordered by id.</summary>
    public IReadOnlyList<SpanRecord> GetSubtree(long spanId)
    {
        if (!_byId.ContainsKey(spanId))
        {
            return [];
        }

        var childrenByParent = Spans.Where(static s => s.ParentId != 0).ToLookup(static s => s.ParentId);
        var visited = new HashSet<long>();
        var pending = new Queue<long>();
        pending.Enqueue(spanId);
        var result = new List<SpanRecord>();
        while (pending.TryDequeue(out var id))
        {
            if (!visited.Add(id))
            {
                continue;
            }

            result.Add(_byId[id]);
            foreach (var child in childrenByParent[id])
            {
                pending.Enqueue(child.Id);
            }
        }

        result.Sort(static (a, b) => a.Id.CompareTo(b.Id));
        return result;
    }

    /// <summary>
    /// Aggregates spans by <see cref="SpanRecord.Name"/>, ordered by <see cref="SpanRollup.TotalDuration"/> descending.
    /// </summary>
    public IReadOnlyList<SpanRollup> GetRollups()
    {
        return
        [
            .. Spans
                .GroupBy(static s => s.Name, StringComparer.Ordinal)
                .Select(static group => new SpanRollup(
                    group.Key,
                    group.Count(),
                    TimeSpan.FromTicks(group.Sum(static s => s.Duration.Ticks)),
                    TimeSpan.FromTicks(group.Sum(static s => s.CpuTime.Ticks)),
                    group.Sum(static s => s.AllocatedBytes)))
                .OrderByDescending(static r => r.TotalDuration)
                .ThenBy(static r => r.Name, StringComparer.Ordinal),
        ];
    }

    /// <summary>Returns the <paramref name="count"/> spans with the largest value of <paramref name="metric"/>.</summary>
    public IReadOnlyList<SpanRecord> GetTopConsumers(SpanCostMetric metric, int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        if (count == 0)
        {
            return [];
        }

        IEnumerable<SpanRecord> ordered = metric switch
        {
            SpanCostMetric.Duration => Spans.OrderByDescending(static s => s.Duration),
            SpanCostMetric.CpuTime => Spans.OrderByDescending(static s => s.CpuTime),
            SpanCostMetric.AllocatedBytes => Spans.OrderByDescending(static s => s.AllocatedBytes),
            _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Unknown cost metric."),
        };
        return [.. ordered.Take(count)];
    }

    /// <summary>Serializes the snapshot to a portable JSON document.</summary>
    public string ToJson() => JsonSerializer.Serialize(ToDto(), SpanBlameJsonContext.Default.SpanSnapshotDto);

    /// <summary>Loads a snapshot previously produced by <see cref="ToJson"/>.</summary>
    public static SpanBlameSnapshot FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var dto = JsonSerializer.Deserialize(json, SpanBlameJsonContext.Default.SpanSnapshotDto)
            ?? throw new JsonException("Snapshot JSON did not contain a snapshot.");
        return FromDto(dto);
    }

    /// <summary>Writes the snapshot as UTF-8 JSON to <paramref name="stream"/>. The stream is not disposed.</summary>
    public void Save(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        JsonSerializer.Serialize(stream, ToDto(), SpanBlameJsonContext.Default.SpanSnapshotDto);
    }

    /// <summary>Writes the snapshot as UTF-8 JSON to the file at <paramref name="path"/>, creating or truncating it.</summary>
    public void Save(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = File.Create(path);
        Save(stream);
    }

    /// <summary>Reads a snapshot written by <see cref="Save(Stream)"/> from <paramref name="stream"/>. The stream is not disposed.</summary>
    public static SpanBlameSnapshot Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var dto = JsonSerializer.Deserialize(stream, SpanBlameJsonContext.Default.SpanSnapshotDto)
            ?? throw new JsonException("Snapshot JSON did not contain a snapshot.");
        return FromDto(dto);
    }

    /// <summary>Reads a snapshot written by <see cref="Save(string)"/> from the file at <paramref name="path"/>.</summary>
    public static SpanBlameSnapshot Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    private SpanSnapshotDto ToDto()
    {
        return new SpanSnapshotDto
        {
            Version = _currentVersion,
            StopwatchFrequency = StopwatchFrequency,
            Spans =
            [
                .. Spans.Select(static s => new SpanRecordDto
                {
                    Id = s.Id,
                    ParentId = s.ParentId,
                    Name = s.Name,
                    Source = s.Source,
                    Kind = s.Kind,
                    TraceId = s.TraceId == default ? null : s.TraceId.ToHexString(),
                    SpanId = s.SpanId == default ? null : s.SpanId.ToHexString(),
                    StartTimestamp = s.StartTimestamp,
                    EndTimestamp = s.EndTimestamp,
                    DurationTicks = s.Duration.Ticks,
                    AllocatedBytes = s.AllocatedBytes,
                    CpuTimeTicks = s.CpuTime.Ticks,
                }),
            ],
        };
    }

    private static SpanBlameSnapshot FromDto(SpanSnapshotDto dto)
    {
        if (dto.Version != _currentVersion)
        {
            throw new NotSupportedException($"Unsupported snapshot version {dto.Version}.");
        }

        var spans = new List<SpanRecord>(dto.Spans?.Count ?? 0);
        foreach (var s in dto.Spans ?? [])
        {
            spans.Add(new SpanRecord(
                s.Id,
                s.Name ?? string.Empty,
                s.Source ?? string.Empty,
                s.Kind,
                ParseTraceId(s.TraceId),
                ParseSpanId(s.SpanId),
                s.ParentId,
                s.StartTimestamp,
                s.EndTimestamp,
                TimeSpan.FromTicks(s.DurationTicks),
                s.AllocatedBytes,
                (long)Math.Round(s.CpuTimeTicks * (double)Stopwatch.Frequency / TimeSpan.TicksPerSecond)));
        }

        return new SpanBlameSnapshot(spans, dto.StopwatchFrequency);
    }

    // ActivityTraceId/ActivitySpanId.CreateFromString rejects all-zero ids, so null, empty, and
    // all-zero hex strings map back to the default id.
    private static ActivityTraceId ParseTraceId(string? value)
        => string.IsNullOrEmpty(value) || value.AsSpan().IndexOfAnyExcept('0') < 0
            ? default
            : ActivityTraceId.CreateFromString(value.AsSpan());

    private static ActivitySpanId ParseSpanId(string? value)
        => string.IsNullOrEmpty(value) || value.AsSpan().IndexOfAnyExcept('0') < 0
            ? default
            : ActivitySpanId.CreateFromString(value.AsSpan());
}
