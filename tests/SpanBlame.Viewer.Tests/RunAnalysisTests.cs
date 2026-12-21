using System.Diagnostics;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class RunAnalysisTests
{
    private const long _ms = TimeSpan.TicksPerMillisecond;

    private static TestSnapshots.SpanSpec Root(long id, string name, long start, long duration, long allocated = 0, long cpu = 0, long parent = 0, string source = "Web", string kind = "Server")
        => new(id, parent, name, source, kind, start, start + duration, duration, allocated, cpu);

    private static TestSnapshots.SpanSpec Open(long id, string name, long start, long parent, long allocated = 0, long cpu = 0, string source = "Bus", string kind = "Producer")
        => new(id, parent, name, source, kind, start, End: 0, DurationTicks: 0, allocated, cpu);

    private static RunAnalysis Sample()
    {
        // GET /orders 15.42 ms > db.query 10.14 ms, serialize 1.37 ms, publish.audit (open)
        var snapshot = TestSnapshots.Create(
            Root(1, "GET /orders", 0, 154200, allocated: 304200, cpu: 31800),
            new TestSnapshots.SpanSpec(2, 1, "db.query", "Npgsql", "Client", 31800, 133200, 101400, 262400, 20400),
            new TestSnapshots.SpanSpec(3, 1, "serialize.json", "Web", "Internal", 134000, 147700, 13700, 41800, 8400),
            Open(4, "publish.audit", 140000, 1, allocated: 0, cpu: 1200),
            new TestSnapshots.SpanSpec(5, 2, "SELECT orders", "Npgsql", "Client", 40000, 90000, 50000, 1000, 5000));
        return RunAnalysis.Create(snapshot);
    }

    [Fact]
    public void Summary_ComputesCountsTotalsAndEnvelope()
    {
        var analysis = Sample();
        var summary = analysis.Summary;

        Assert.Equal(5, summary.SpanCount);
        Assert.Equal(154200, summary.TotalDuration.Ticks);
        Assert.Equal(31800 + 20400 + 8400 + 1200 + 5000, summary.TotalCpuTime.Ticks);
        Assert.Equal(304200 + 262400 + 41800 + 1000, summary.TotalAllocatedBytes);
        Assert.Equal(TestSnapshots.Frequency, summary.StopwatchFrequency);
        Assert.Equal(1, summary.OpenSpanCount);
        Assert.Equal(0, summary.HierarchyWarningCount);
        Assert.False(summary.IsEmpty);
    }

    [Fact]
    public void Rows_AreDepthFirstAndOrderedByStart()
    {
        var analysis = Sample();
        Assert.Equal([1L, 2L, 5L, 3L, 4L], analysis.Rows.Select(r => r.Span.Id));

        var root = analysis.Rows[0];
        Assert.Equal(0, root.Depth);
        Assert.Equal(3, root.ChildCount);
        Assert.False(root.IsOpen);

        Assert.Equal(1, analysis.Rows[1].Depth); // db.query
        Assert.Equal(2, analysis.Rows[2].Depth); // SELECT orders under db.query
        Assert.Equal(1, analysis.Rows[3].Depth); // serialize.json
        Assert.Equal(1, analysis.Rows[4].Depth); // publish.audit
        Assert.True(analysis.Rows[4].IsOpen);
    }

    [Fact]
    public void RelativeTimes_AreMeasuredFromEarliestStart()
    {
        var analysis = Sample();
        var dbQuery = analysis.Rows[1].Span;

        Assert.Equal(TimeSpan.FromMilliseconds(3.18), analysis.RelativeStart(dbQuery));
        Assert.Equal(TimeSpan.FromMilliseconds(13.32), analysis.RelativeEnd(dbQuery));

        // Open span extends to the end of the run.
        var open = analysis.Rows[4].Span;
        Assert.Equal(analysis.Summary.TotalDuration, analysis.RelativeEnd(open));
    }

    [Fact]
    public void RelativeTimes_ConvertStopwatchTicksWithFrequency()
    {
        // Frequency 1000 Hz: 1 timestamp tick = 1 ms.
        var snapshot = TestSnapshots.Create(
            frequency: 1000,
            new TestSnapshots.SpanSpec(1, 0, "root", Start: 1000, End: 1010, DurationTicks: 10 * _ms),
            new TestSnapshots.SpanSpec(2, 1, "child", Start: 1003, End: 1008, DurationTicks: 5 * _ms));
        var analysis = RunAnalysis.Create(snapshot);

        Assert.Equal(TimeSpan.FromMilliseconds(10), analysis.Summary.TotalDuration);
        Assert.Equal(TimeSpan.FromMilliseconds(3), analysis.RelativeStart(analysis.Rows[1].Span));
        Assert.Equal(TimeSpan.FromMilliseconds(8), analysis.RelativeEnd(analysis.Rows[1].Span));
    }

    [Fact]
    public void MissingParent_IsPlacedAtRootAndCounted()
    {
        var snapshot = TestSnapshots.Create(
            Root(1, "root", 0, 1000),
            Root(2, "orphan", 100, 200, parent: 99));
        var analysis = RunAnalysis.Create(snapshot);

        Assert.Equal(1, analysis.Summary.MissingParentCount);
        Assert.Equal(0, analysis.Summary.CycleSpanCount);
        Assert.Equal(1, analysis.Summary.HierarchyWarningCount);
        Assert.Contains(2, analysis.AffectedSpanIds);
        var orphan = analysis.Rows.Single(r => r.Span.Id == 2);
        Assert.Equal(0, orphan.Depth);
        Assert.True(orphan.IsAffected);
    }

    [Fact]
    public void ParentCycle_IsBrokenAtRootLevel()
    {
        var snapshot = TestSnapshots.Create(
            Root(1, "a", 0, 100, parent: 2),
            Root(2, "b", 10, 100, parent: 1),
            Root(3, "child-of-a", 20, 50, parent: 1));
        var analysis = RunAnalysis.Create(snapshot);

        Assert.Equal(2, analysis.Summary.CycleSpanCount);
        Assert.Equal(0, analysis.Summary.MissingParentCount);
        Assert.Equal(3, analysis.Rows.Count);
        Assert.Equal([1L, 3L, 2L], analysis.Rows.Select(r => r.Span.Id));
        Assert.Equal(0, analysis.Rows.Single(r => r.Span.Id == 1).Depth);
        Assert.Equal(1, analysis.Rows.Single(r => r.Span.Id == 3).Depth);
        Assert.Equal(0, analysis.Rows.Single(r => r.Span.Id == 2).Depth);
        Assert.Contains(1, analysis.AffectedSpanIds);
        Assert.Contains(2, analysis.AffectedSpanIds);
        Assert.DoesNotContain(3, analysis.AffectedSpanIds);
    }

    [Fact]
    public void SelfParent_IsTreatedAsCycle()
    {
        var snapshot = TestSnapshots.Create(Root(1, "self", 0, 100, parent: 1));
        var analysis = RunAnalysis.Create(snapshot);

        Assert.Equal(1, analysis.Summary.CycleSpanCount);
        Assert.Equal(0, analysis.Rows[0].Depth);
    }

    [Fact]
    public void EmptySnapshot_HasZeroSummary()
    {
        var analysis = RunAnalysis.Create(TestSnapshots.Create());
        Assert.True(analysis.Summary.IsEmpty);
        Assert.Equal(TimeSpan.Zero, analysis.Summary.TotalDuration);
        Assert.Empty(analysis.Rows);
        Assert.Empty(analysis.Apply(SpanFilter.Empty).Rows);
    }

    [Fact]
    public void Filter_QueryMatchesNameSourceAndTraceId()
    {
        const string trace = "4bf92f3577b34da6a3ce929d0e0e4736";
        var snapshot = TestSnapshots.Create(
            new TestSnapshots.SpanSpec(1, 0, "GET /orders", "Web", "Server", 0, 1000, 1000, TraceId: trace),
            new TestSnapshots.SpanSpec(2, 1, "db.query", "Npgsql", "Client", 100, 600, 500));
        var analysis = RunAnalysis.Create(snapshot);

        Assert.Equal([1L], analysis.Apply(new SpanFilter(Query: "orders")).Spans.Select(s => s.Id));
        Assert.Equal([2L], analysis.Apply(new SpanFilter(Query: "npgsql")).Spans.Select(s => s.Id));
        Assert.Equal([1L], analysis.Apply(new SpanFilter(Query: "4BF92F35")).Spans.Select(s => s.Id));
        Assert.Equal([1L, 2L], analysis.Apply(new SpanFilter(Query: "  ")).Spans.Select(s => s.Id));
        Assert.Empty(analysis.Apply(new SpanFilter(Query: "nothing")).Spans);
    }

    [Fact]
    public void Filter_KindAndOpenOnly()
    {
        var analysis = Sample();
        Assert.Equal([2L, 5L], analysis.Apply(new SpanFilter(Kind: ActivityKind.Client)).Spans.Select(s => s.Id));
        Assert.Equal([4L], analysis.Apply(new SpanFilter(OpenOnly: true)).Spans.Select(s => s.Id));
        Assert.Equal([4L], analysis.Apply(new SpanFilter(Kind: ActivityKind.Producer, OpenOnly: true)).Spans.Select(s => s.Id));
    }

    [Fact]
    public void Filter_SubtreeIncludesDescendantsAndRebasesDepth()
    {
        var analysis = Sample();
        var view = analysis.Apply(new SpanFilter(SubtreeRootId: 2));

        Assert.Equal([2L, 5L], view.Rows.Select(r => r.Span.Id));
        Assert.Equal(0, view.Rows[0].Depth);
        Assert.Equal(1, view.Rows[1].Depth);
        Assert.Equal(1, view.Rows[0].ChildCount);
        Assert.Equal(0, view.Rows[1].ChildCount);
        Assert.Equal([2L, 5L], view.Spans.Select(s => s.Id));
        Assert.Empty(analysis.Apply(new SpanFilter(SubtreeRootId: 999)).Rows);
    }

    [Fact]
    public void Filter_TimeRange_OverlapsAndIncludesOpenSpans()
    {
        var analysis = Sample();
        // 5.00 ms .. 8.00 ms overlaps the root, db.query (3.18-13.32) and SELECT orders (4.00-9.00),
        // not serialize (13.40-14.77).
        var view = analysis.Apply(new SpanFilter(Range: new TimeRange(TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(8))));
        Assert.Equal([1L, 2L, 5L], view.Spans.Select(s => s.Id));

        // 14.20 ms .. 15.00 ms overlaps the root, serialize (13.40-14.77) and the open publish.audit span (starts at 14.00).
        var late = analysis.Apply(new SpanFilter(Range: new TimeRange(TimeSpan.FromMilliseconds(14.2), TimeSpan.FromMilliseconds(15.0))));
        Assert.Equal([1L, 3L, 4L], late.Spans.Select(s => s.Id));
    }

    [Fact]
    public void Filter_AffectedOnly_ShowsMissingParentAndCycleSpans()
    {
        var snapshot = TestSnapshots.Create(
            Root(1, "root", 0, 1000),
            Root(2, "orphan", 100, 200, parent: 99),
            Root(3, "loop-a", 10, 100, parent: 4),
            Root(4, "loop-b", 20, 100, parent: 3));
        var analysis = RunAnalysis.Create(snapshot);
        var view = analysis.Apply(new SpanFilter(AffectedOnly: true));

        Assert.Equal([2L, 3L, 4L], view.Spans.Select(s => s.Id).Order());
    }

    [Fact]
    public void Filter_CombinesCriteria()
    {
        var analysis = Sample();
        var view = analysis.Apply(new SpanFilter(Query: "npgsql", Kind: ActivityKind.Client));
        Assert.Equal([2L, 5L], view.Spans.Select(s => s.Id));
        var none = analysis.Apply(new SpanFilter(Query: "db", Kind: ActivityKind.Server));
        Assert.Empty(none.Spans);
    }

    [Fact]
    public void Filter_IsActiveCountsCriteria()
    {
        Assert.False(SpanFilter.Empty.IsActive);
        Assert.Equal(0, SpanFilter.Empty.ActiveCount);
        Assert.Equal(2, new SpanFilter(Query: "x", OpenOnly: true).ActiveCount);
        Assert.Equal(3, new SpanFilter(Query: "x", Kind: ActivityKind.Client, Range: new TimeRange(TimeSpan.Zero, TimeSpan.FromSeconds(1))).ActiveCount);
    }

    [Fact]
    public void Rollups_GroupByNameAndSortByDuration()
    {
        var view = Sample().Apply(SpanFilter.Empty);
        Assert.Equal(5, view.Rollups.Count);

        var first = view.Rollups[0];
        Assert.Equal("GET /orders", first.Name);
        Assert.Equal(1, first.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(15.42), first.TotalDuration);
        Assert.Equal(304200, first.TotalAllocatedBytes);
        Assert.False(first.HasOpenSpans);

        var publish = view.Rollups.Single(r => r.Name == "publish.audit");
        Assert.True(publish.HasOpenSpans);
        Assert.Equal(1, publish.OpenCount);
        Assert.Equal(TimeSpan.Zero, publish.TotalDuration);

        // Sorted descending by total duration.
        for (var i = 1; i < view.Rollups.Count; i++)
        {
            Assert.True(view.Rollups[i - 1].TotalDuration >= view.Rollups[i].TotalDuration);
        }
    }

    [Fact]
    public void Rollups_AggregateRepeatedNames()
    {
        var snapshot = TestSnapshots.Create(
            Root(1, "root", 0, 1000),
            Root(2, "db.query", 10, 100, allocated: 50, cpu: 5, parent: 1),
            Root(3, "db.query", 200, 100, allocated: 70, cpu: 7, parent: 1));
        var rollup = RunAnalysis.Create(snapshot).Apply(SpanFilter.Empty).Rollups.Single(r => r.Name == "db.query");

        Assert.Equal(2, rollup.Count);
        Assert.Equal(TimeSpan.FromTicks(200), rollup.TotalDuration);
        Assert.Equal(TimeSpan.FromTicks(12), rollup.TotalCpuTime);
        Assert.Equal(120, rollup.TotalAllocatedBytes);
    }

    [Fact]
    public void TopConsumers_OrderByMetric()
    {
        var view = Sample().Apply(SpanFilter.Empty);

        var byDuration = view.GetTopConsumers(SpanCostMetric.Duration, 2);
        Assert.Equal([1L, 2L], byDuration.Select(s => s.Id));

        var byCpu = view.GetTopConsumers(SpanCostMetric.CpuTime, 2);
        Assert.Equal([1L, 2L], byCpu.Select(s => s.Id));

        var byAllocated = view.GetTopConsumers(SpanCostMetric.AllocatedBytes, 1);
        Assert.Equal([1L], byAllocated.Select(s => s.Id));

        Assert.Empty(view.GetTopConsumers(SpanCostMetric.Duration, 0));
        Assert.Equal(5, view.GetTopConsumers(SpanCostMetric.Duration, 100).Count);
    }

    [Fact]
    public void FilteredView_ComputesRollupsAndTopConsumersOverFilteredSpans()
    {
        var view = Sample().Apply(new SpanFilter(Query: "db"));
        // Matches db.query (2) and 'SELECT orders' has source Npgsql? no — query matches only db.query.
        Assert.Equal([2L], view.Spans.Select(s => s.Id));
        Assert.Equal("db.query", view.Rollups.Single().Name);
    }
}
