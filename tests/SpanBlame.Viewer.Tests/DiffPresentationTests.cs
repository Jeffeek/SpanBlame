using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class DiffPresentationTests
{
    private const long _ms = TimeSpan.TicksPerMillisecond;

    private static SpanBlameSnapshot Snapshot(params TestSnapshots.SpanSpec[] spans) => TestSnapshots.Create(spans);

    private static TestSnapshots.SpanSpec Span(long id, long parent, string name, long durationMs, long allocated = 0, long cpuMs = 0, string source = "Web", string? traceId = null)
        => new(id, parent, name, source, "Server", 0, durationMs * _ms, durationMs * _ms, allocated, cpuMs * _ms, traceId);

    [Fact]
    public void IdentityOptions_ExposeFiveKeyChoices()
    {
        Assert.Equal(5, IdentityOptions.All.Count);
        Assert.Equal(["NamePath", "NamePath | Source", "Source", "TraceId", "TraceId | NamePath"], IdentityOptions.All.Select(o => o.Label));
        Assert.Equal(SpanIdentityParts.NamePath, IdentityOptions.Default.Parts);
        Assert.Same(IdentityOptions.All[1], IdentityOptions.Find(SpanIdentityParts.NamePath | SpanIdentityParts.Source));
        Assert.Same(IdentityOptions.Default, IdentityOptions.Find(0));
        Assert.All(IdentityOptions.All, o => Assert.False(string.IsNullOrWhiteSpace(o.Example)));
    }

    [Fact]
    public void Build_ClassifiesMatchedBaselineOnlyAndCurrentOnly()
    {
        var baseline = Snapshot(
            Span(1, 0, "GET /orders", 15),
            Span(2, 1, "db.query", 10),
            Span(3, 1, "cache.miss", 2));
        var current = Snapshot(
            Span(1, 0, "GET /orders", 25),
            Span(2, 1, "db.query", 20),
            Span(4, 1, "retry.backoff", 3));

        var rows = DiffRows.Build(SpanBlameDiff.Compare(baseline, current));
        var byIdentity = rows.ToDictionary(r => r.Identity);

        Assert.Equal(DiffRowStatus.Matched, byIdentity["GET /orders"].Status);
        Assert.Equal(DiffRowStatus.Matched, byIdentity["GET /orders > db.query"].Status);
        Assert.Equal(DiffRowStatus.BaselineOnly, byIdentity["GET /orders > cache.miss"].Status);
        Assert.Equal(DiffRowStatus.CurrentOnly, byIdentity["GET /orders > retry.backoff"].Status);
    }

    [Fact]
    public void Build_DefaultOrderIsDurationDeltaDescending()
    {
        var baseline = Snapshot(Span(1, 0, "a", 10), Span(2, 0, "b", 10));
        var current = Snapshot(Span(1, 0, "a", 11), Span(2, 0, "b", 30));

        var rows = DiffRows.Build(SpanBlameDiff.Compare(baseline, current));
        Assert.Equal(["b", "a"], rows.Select(r => r.Identity));
    }

    [Fact]
    public void Sort_ByColumnAndDirection_WithIdentityTieBreak()
    {
        var baseline = Snapshot(
            Span(1, 0, "a", 10, allocated: 100, cpuMs: 1),
            Span(2, 0, "b", 10, allocated: 200, cpuMs: 2),
            Span(3, 0, "c", 10, allocated: 300, cpuMs: 3));
        var current = Snapshot(
            Span(1, 0, "a", 30, allocated: 150, cpuMs: 2),
            Span(2, 0, "b", 30, allocated: 250, cpuMs: 2),
            Span(3, 0, "c", 30, allocated: 250, cpuMs: 2));
        var rows = DiffRows.Build(SpanBlameDiff.Compare(baseline, current));

        // Every duration delta is +20ms -> identity ascending tie-break in both directions.
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.DurationDelta, descending: true).Select(r => r.Identity));
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.DurationDelta, descending: false).Select(r => r.Identity));

        // Identity column sorts directly.
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.Identity, descending: false).Select(r => r.Identity));
        Assert.Equal(["c", "b", "a"], DiffRows.Sort(rows, DiffSortColumn.Identity, descending: true).Select(r => r.Identity));

        // Allocated deltas: a=50, b=50, c=-50 -> desc: a,b,c (tie on identity), asc: c,a,b.
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.AllocatedBytesDelta, descending: true).Select(r => r.Identity));
        Assert.Equal(["c", "a", "b"], DiffRows.Sort(rows, DiffSortColumn.AllocatedBytesDelta, descending: false).Select(r => r.Identity));

        // CPU deltas: a=+1, b=0, c=-1.
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.CpuTimeDelta, descending: true).Select(r => r.Identity));
        Assert.Equal(["c", "b", "a"], DiffRows.Sort(rows, DiffSortColumn.CpuTimeDelta, descending: false).Select(r => r.Identity));

        // Count deltas are all zero -> identity tie-break.
        Assert.Equal(["a", "b", "c"], DiffRows.Sort(rows, DiffSortColumn.CountDelta, descending: true).Select(r => r.Identity));
    }

    [Fact]
    public void FilterQueryFor_ExtractsNameOrTraceFromIdentity()
    {
        Assert.Equal("db.query", DiffRows.FilterQueryFor("GET /orders > db.query", SpanIdentityParts.NamePath));
        Assert.Equal("db.query", DiffRows.FilterQueryFor("Web:GET /orders > Npgsql:db.query", SpanIdentityParts.NamePath | SpanIdentityParts.Source));
        Assert.Equal("Npgsql", DiffRows.FilterQueryFor("Web > Npgsql", SpanIdentityParts.Source));
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", DiffRows.FilterQueryFor("4bf92f3577b34da6a3ce929d0e0e4736", SpanIdentityParts.TraceId));
        Assert.Equal("4bf92f3577b34da6a3ce929d0e0e4736", DiffRows.FilterQueryFor("4bf92f3577b34da6a3ce929d0e0e4736 > GET /orders > db.query", SpanIdentityParts.TraceId | SpanIdentityParts.NamePath));
    }

    [Fact]
    public void FilterQueryFor_KeepsColonsInsideSpanName()
    {
        Assert.Equal("GET https://example", DiffRows.FilterQueryFor("Web:GET https://example", SpanIdentityParts.NamePath | SpanIdentityParts.Source));
        Assert.Equal("db.query", DiffRows.FilterQueryFor("Web:GET https://example > Npgsql:db.query", SpanIdentityParts.NamePath | SpanIdentityParts.Source));
        Assert.Equal("db.query", DiffRows.FilterQueryFor("GET https://example > db.query", SpanIdentityParts.NamePath));
    }

    [Fact]
    public void StatusLabel_MatchesDesignCopy()
    {
        Assert.Equal("Matched", DiffRows.StatusLabel(DiffRowStatus.Matched));
        Assert.Equal("Baseline only", DiffRows.StatusLabel(DiffRowStatus.BaselineOnly));
        Assert.Equal("Current only", DiffRows.StatusLabel(DiffRowStatus.CurrentOnly));
    }

    [Fact]
    public void Deltas_FeedFormatterForTableCells()
    {
        var baseline = Snapshot(Span(1, 0, "GET /orders", 10));
        var current = Snapshot(Span(1, 0, "GET /orders", 20));
        var entry = SpanBlameDiff.Compare(baseline, current).Entries.Single();

        Assert.Equal("+10.00 ms \u2191", ValueFormatter.FormatDeltaDuration(entry.DurationDelta, DurationFormat.Auto));
        Assert.Equal("0 B", ValueFormatter.FormatDeltaBytes(entry.AllocatedBytesDelta, ByteUnits.Si));
        Assert.Equal("0", ValueFormatter.FormatDeltaCount(entry.CountDelta));
        Assert.Equal("+100.0%", ValueFormatter.FormatPercentDelta(entry.Baseline.Duration.Ticks, entry.Current.Duration.Ticks));
    }
}
