using System.Text.Json;
using SpanBlame.Internal;

namespace SpanBlame;

/// <summary>Run-to-run comparison of two snapshots, grouped by span identity.</summary>
public sealed class SpanBlameDiff
{
    private const int _currentVersion = 1;
    private const string _pathSeparator = " > ";
    private const SpanIdentityParts _allParts = SpanIdentityParts.NamePath | SpanIdentityParts.TraceId | SpanIdentityParts.Source;

    private SpanBlameDiff(IReadOnlyList<SpanDiffEntry> entries)
    {
        Entries = entries;
    }

    /// <summary>
    /// Comparison entries ordered by <see cref="SpanDiffEntry.DurationDelta"/> descending, then by
    /// identity. Positive deltas are regressions (the current run cost more); negative deltas are
    /// improvements.
    /// </summary>
    public IReadOnlyList<SpanDiffEntry> Entries { get; }

    /// <summary>
    /// Compares <paramref name="current"/> against <paramref name="baseline"/> by span identity.
    /// Spans sharing an identity are aggregated.
    /// </summary>
    /// <param name="baseline">The reference run.</param>
    /// <param name="current">The run being compared against the baseline.</param>
    /// <param name="parts">
    /// Fields included in the identity. With <see cref="SpanIdentityParts.NamePath"/> (the default)
    /// the identity is the ancestry path of span names from the outermost ancestor present in the run;
    /// <see cref="SpanIdentityParts.TraceId"/> prefixes it with the trace id, and
    /// <see cref="SpanIdentityParts.Source"/> qualifies each path element as <c>"source:name"</c>.
    /// </param>
    public static SpanBlameDiff Compare(
        SpanBlameSnapshot baseline,
        SpanBlameSnapshot current,
        SpanIdentityParts parts = SpanIdentityParts.NamePath)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(current);
        if (parts == 0 || (parts & ~_allParts) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(parts), parts, "SpanIdentityParts must be a non-empty combination of NamePath, TraceId, and Source.");
        }

        var baselineCosts = Aggregate(baseline, parts);
        var currentCosts = Aggregate(current, parts);
        var identities = new HashSet<string>(baselineCosts.Keys, StringComparer.Ordinal);
        identities.UnionWith(currentCosts.Keys);

        var entries = new List<SpanDiffEntry>(identities.Count);
        foreach (var identity in identities)
        {
            baselineCosts.TryGetValue(identity, out var before);
            currentCosts.TryGetValue(identity, out var after);
            entries.Add(new SpanDiffEntry(identity, before, after));
        }

        entries.Sort(static (a, b) =>
        {
            var byDuration = b.DurationDelta.CompareTo(a.DurationDelta);
            return byDuration != 0 ? byDuration : string.CompareOrdinal(a.Identity, b.Identity);
        });
        return new SpanBlameDiff(entries);
    }

    /// <summary>Serializes the diff to a portable JSON document.</summary>
    public string ToJson() => JsonSerializer.Serialize(ToDto(), SpanBlameJsonContext.Default.SpanDiffDto);

    /// <summary>Loads a diff previously produced by <see cref="ToJson"/>.</summary>
    public static SpanBlameDiff FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var dto = JsonSerializer.Deserialize(json, SpanBlameJsonContext.Default.SpanDiffDto)
            ?? throw new JsonException("Diff JSON did not contain a diff.");
        return FromDto(dto);
    }

    /// <summary>Writes the diff as UTF-8 JSON to <paramref name="stream"/>. The stream is not disposed.</summary>
    public void Save(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        JsonSerializer.Serialize(stream, ToDto(), SpanBlameJsonContext.Default.SpanDiffDto);
    }

    /// <summary>Writes the diff as UTF-8 JSON to the file at <paramref name="path"/>, creating or truncating it.</summary>
    public void Save(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = File.Create(path);
        Save(stream);
    }

    /// <summary>Reads a diff written by <see cref="Save(Stream)"/> from <paramref name="stream"/>. The stream is not disposed.</summary>
    public static SpanBlameDiff Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var dto = JsonSerializer.Deserialize(stream, SpanBlameJsonContext.Default.SpanDiffDto)
            ?? throw new JsonException("Diff JSON did not contain a diff.");
        return FromDto(dto);
    }

    /// <summary>Reads a diff written by <see cref="Save(string)"/> from the file at <paramref name="path"/>.</summary>
    public static SpanBlameDiff Load(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        using var stream = File.OpenRead(path);
        return Load(stream);
    }

    private static Dictionary<string, SpanCost> Aggregate(SpanBlameSnapshot snapshot, SpanIdentityParts parts)
    {
        var byId = new Dictionary<long, SpanRecord>(snapshot.Spans.Count);
        foreach (var span in snapshot.Spans)
        {
            byId[span.Id] = span;
        }

        var accumulators = new Dictionary<string, Accumulator>(StringComparer.Ordinal);
        foreach (var span in snapshot.Spans)
        {
            var identity = BuildIdentity(span, byId, parts);
            if (!accumulators.TryGetValue(identity, out var accumulator))
            {
                accumulator = new Accumulator();
                accumulators[identity] = accumulator;
            }

            accumulator.Count++;
            accumulator.DurationTicks += span.Duration.Ticks;
            accumulator.CpuTimeTicks += span.CpuTime.Ticks;
            accumulator.AllocatedBytes += span.AllocatedBytes;
        }

        var costs = new Dictionary<string, SpanCost>(accumulators.Count, StringComparer.Ordinal);
        foreach (var (identity, accumulator) in accumulators)
        {
            costs[identity] = new SpanCost(
                accumulator.Count,
                TimeSpan.FromTicks(accumulator.DurationTicks),
                TimeSpan.FromTicks(accumulator.CpuTimeTicks),
                accumulator.AllocatedBytes);
        }

        return costs;
    }

    private static string BuildIdentity(SpanRecord span, Dictionary<long, SpanRecord> byId, SpanIdentityParts parts)
    {
        var includeName = (parts & SpanIdentityParts.NamePath) != 0;
        var includeSource = (parts & SpanIdentityParts.Source) != 0;
        var elements = new List<string>();
        var visited = new HashSet<long>();
        for (var current = span; current is not null && visited.Add(current.Id); current = NextParent(current, byId))
        {
            if (includeName)
            {
                elements.Add(includeSource ? $"{current.Source}:{current.Name}" : current.Name);
            }
            else if (includeSource)
            {
                elements.Add(current.Source);
            }
        }

        elements.Reverse();
        if ((parts & SpanIdentityParts.TraceId) != 0)
        {
            elements.Insert(0, span.TraceId.ToHexString());
        }

        return string.Join(_pathSeparator, elements);
    }

    private static SpanRecord? NextParent(SpanRecord span, Dictionary<long, SpanRecord> byId)
        => span.ParentId != 0 && byId.TryGetValue(span.ParentId, out var parent) ? parent : null;

    private SpanDiffDto ToDto()
    {
        return new SpanDiffDto
        {
            Version = _currentVersion,
            Entries =
            [
                .. Entries.Select(static e => new SpanDiffEntryDto
                {
                    Identity = e.Identity,
                    Baseline = ToDto(e.Baseline),
                    Current = ToDto(e.Current),
                }),
            ],
        };
    }

    private static SpanCostDto ToDto(SpanCost cost)
    {
        return new SpanCostDto
        {
            Count = cost.Count,
            DurationTicks = cost.Duration.Ticks,
            CpuTimeTicks = cost.CpuTime.Ticks,
            AllocatedBytes = cost.AllocatedBytes,
        };
    }

    private static SpanBlameDiff FromDto(SpanDiffDto dto)
    {
        if (dto.Version != _currentVersion)
        {
            throw new NotSupportedException($"Unsupported diff version {dto.Version}.");
        }

        var entries = new List<SpanDiffEntry>(dto.Entries?.Count ?? 0);
        foreach (var entry in dto.Entries ?? [])
        {
            entries.Add(new SpanDiffEntry(
                entry.Identity ?? string.Empty,
                ToCost(entry.Baseline),
                ToCost(entry.Current)));
        }

        return new SpanBlameDiff(entries);
    }

    private static SpanCost ToCost(SpanCostDto? dto)
        => dto is null
            ? default
            : new SpanCost(
                dto.Count,
                TimeSpan.FromTicks(dto.DurationTicks),
                TimeSpan.FromTicks(dto.CpuTimeTicks),
                dto.AllocatedBytes);

    private sealed class Accumulator
    {
        public int Count;

        public long DurationTicks;

        public long CpuTimeTicks;

        public long AllocatedBytes;
    }
}
