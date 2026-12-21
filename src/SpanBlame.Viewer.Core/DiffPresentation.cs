namespace SpanBlame.Viewer.Core;

/// <summary>One selectable identity key for the Compare view.</summary>
public sealed record IdentityOption(string Label, SpanIdentityParts Parts, string Example);

public static class IdentityOptions
{
    public static IReadOnlyList<IdentityOption> All { get; } =
    [
        new("NamePath", SpanIdentityParts.NamePath, "GET /orders > db.query"),
        new("NamePath | Source", SpanIdentityParts.NamePath | SpanIdentityParts.Source, "Web:GET /orders > Npgsql:db.query"),
        new("Source", SpanIdentityParts.Source, "Web > Npgsql"),
        new("TraceId", SpanIdentityParts.TraceId, "4bf92f3577b34da6a3ce929d0e0e4736"),
        new("TraceId | NamePath", SpanIdentityParts.TraceId | SpanIdentityParts.NamePath, "4bf92f3577b34da6a3ce929d0e0e4736 > GET /orders > db.query"),
    ];

    public static IdentityOption Default => All[0];

    public static IdentityOption Find(SpanIdentityParts parts)
        => All.FirstOrDefault(o => o.Parts == parts) ?? Default;
}

public enum DiffRowStatus
{
    Matched,
    BaselineOnly,
    CurrentOnly,
}

public enum DiffSortColumn
{
    Identity,
    CountDelta,
    DurationDelta,
    CpuTimeDelta,
    AllocatedBytesDelta,
}

/// <summary>A diff entry with its presence status and a stable identity for selection.</summary>
public sealed record DiffRow(SpanDiffEntry Entry, DiffRowStatus Status)
{
    public string Identity => Entry.Identity;
}

/// <summary>Presentation helpers for run-to-run diffs: status, sorting, and Explorer navigation.</summary>
public static class DiffRows
{
    private const string _pathSeparator = " > ";

    public static IReadOnlyList<DiffRow> Build(SpanBlameDiff diff)
    {
        ArgumentNullException.ThrowIfNull(diff);
        return [.. diff.Entries.Select(static e => new DiffRow(e, StatusOf(e)))];
    }

    public static DiffRowStatus StatusOf(SpanDiffEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (entry.Baseline.Count == 0)
        {
            return DiffRowStatus.CurrentOnly;
        }

        if (entry.Current.Count == 0)
        {
            return DiffRowStatus.BaselineOnly;
        }

        return DiffRowStatus.Matched;
    }

    /// <summary>
    /// Returns a copy of <paramref name="rows"/> ordered by <paramref name="column"/>. Ties always
    /// break on identity in ordinal ascending order so the table is deterministic.
    /// </summary>
    public static IReadOnlyList<DiffRow> Sort(IReadOnlyList<DiffRow> rows, DiffSortColumn column, bool descending)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var sorted = new List<DiffRow>(rows);
        sorted.Sort((a, b) =>
        {
            int primary = column switch
            {
                DiffSortColumn.Identity => 0,
                DiffSortColumn.CountDelta => a.Entry.CountDelta.CompareTo(b.Entry.CountDelta),
                DiffSortColumn.DurationDelta => a.Entry.DurationDelta.CompareTo(b.Entry.DurationDelta),
                DiffSortColumn.CpuTimeDelta => a.Entry.CpuTimeDelta.CompareTo(b.Entry.CpuTimeDelta),
                DiffSortColumn.AllocatedBytesDelta => a.Entry.AllocatedBytesDelta.CompareTo(b.Entry.AllocatedBytesDelta),
                _ => 0,
            };

            if (column == DiffSortColumn.Identity)
            {
                var byIdentity = string.CompareOrdinal(a.Identity, b.Identity);
                return descending ? -byIdentity : byIdentity;
            }

            if (primary != 0)
            {
                return descending ? -primary : primary;
            }

            return string.CompareOrdinal(a.Identity, b.Identity);
        });
        return sorted;
    }

    /// <summary>
    /// Extracts the Explorer filter query that finds the spans behind a diff identity:
    /// the trace id when the trace id is part of the identity, otherwise the innermost span name
    /// (or source name for a Source-only identity).
    /// </summary>
    public static string FilterQueryFor(string identity, SpanIdentityParts parts)
    {
        ArgumentNullException.ThrowIfNull(identity);
        var segments = identity.Split(_pathSeparator);
        if ((parts & SpanIdentityParts.TraceId) != 0)
        {
            return segments[0];
        }

        var leaf = segments[^1];
        var hasName = (parts & SpanIdentityParts.NamePath) != 0;
        var hasSource = (parts & SpanIdentityParts.Source) != 0;
        if (hasName && hasSource)
        {
            // Path elements are qualified as "source:name"; the source precedes the first colon.
            var colon = leaf.IndexOf(':', StringComparison.Ordinal);
            if (colon >= 0 && colon < leaf.Length - 1)
            {
                return leaf[(colon + 1)..];
            }
        }

        return leaf;
    }

    public static string StatusLabel(DiffRowStatus status) => status switch
    {
        DiffRowStatus.BaselineOnly => "Baseline only",
        DiffRowStatus.CurrentOnly => "Current only",
        _ => "Matched",
    };
}
