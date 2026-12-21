using System.Diagnostics;
using System.Text.Json;
using SpanBlame.Internal;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class QueryTests
{
    private static SpanRecord MakeSpan(
        long id,
        string name = "op",
        long parentId = 0,
        long start = 0,
        long end = 0,
        double durationMs = 0,
        long allocatedBytes = 0,
        long cpuTicks = 0)
        => new(
            id,
            name,
            "TestSource",
            ActivityKind.Internal,
            default,
            default,
            parentId,
            start,
            end,
            TimeSpan.FromMilliseconds(durationMs),
            allocatedBytes,
            cpuTicks);

    private static SpanBlameSnapshot CreateSnapshot(params SpanRecord[] spans)
        => new(spans, Stopwatch.Frequency);

    private static void AssertSameSpans(SpanBlameSnapshot original, SpanBlameSnapshot restored)
    {
        Assert.Equal(original.StopwatchFrequency, restored.StopwatchFrequency);
        Assert.Equal(original.Spans.Count, restored.Spans.Count);
        for (var i = 0; i < original.Spans.Count; i++)
        {
            var a = original.Spans[i];
            var b = restored.Spans[i];
            Assert.Equal(a.Id, b.Id);
            Assert.Equal(a.ParentId, b.ParentId);
            Assert.Equal(a.Name, b.Name);
            Assert.Equal(a.Source, b.Source);
            Assert.Equal(a.Kind, b.Kind);
            Assert.Equal(a.TraceId, b.TraceId);
            Assert.Equal(a.SpanId, b.SpanId);
            Assert.Equal(a.StartTimestamp, b.StartTimestamp);
            Assert.Equal(a.EndTimestamp, b.EndTimestamp);
            Assert.Equal(a.Duration, b.Duration);
            Assert.Equal(a.AllocatedBytes, b.AllocatedBytes);
            Assert.True((a.CpuTime - b.CpuTime).Duration() <= TimeSpan.FromTicks(1), $"cpu time drifted: {a.CpuTime} vs {b.CpuTime}");
        }
    }

    [Fact]
    public void Spans_AreOrderedById()
    {
        var snapshot = CreateSnapshot(MakeSpan(3), MakeSpan(1), MakeSpan(2));

        Assert.Equal([1, 2, 3], snapshot.Spans.Select(s => s.Id));
    }

    [Fact]
    public void FindByName_MatchesExactNameOrderedById()
    {
        var snapshot = CreateSnapshot(
            MakeSpan(3, "GET"),
            MakeSpan(1, "GET /orders"),
            MakeSpan(2, "GET"),
            MakeSpan(4, "get"));

        Assert.Equal([2, 3], snapshot.FindByName("GET").Select(s => s.Id));
        Assert.Empty(snapshot.FindByName("missing"));
    }

    [Fact]
    public void FindByName_Null_Throws()
    {
        var snapshot = CreateSnapshot();

        Assert.Throws<ArgumentNullException>(() => snapshot.FindByName(null!));
    }

    [Fact]
    public void FindInTimeRange_ReturnsOverlappingSpans()
    {
        var snapshot = CreateSnapshot(
            MakeSpan(1, start: 0, end: 100),
            MakeSpan(2, start: 100, end: 200),
            MakeSpan(3, start: 300, end: 400),
            MakeSpan(4, start: 50, end: 0));

        var found = snapshot.FindInTimeRange(50, 150);

        Assert.Equal([1, 2, 4], found.Select(s => s.Id));
        Assert.Equal([3, 4], snapshot.FindInTimeRange(300, 300).Select(s => s.Id));
    }

    [Fact]
    public void FindInTimeRange_EndBeforeStart_Throws()
    {
        var snapshot = CreateSnapshot();

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.FindInTimeRange(150, 50));
    }

    [Fact]
    public void GetSubtree_ReturnsSpanAndDescendantsOrderedById()
    {
        var snapshot = CreateSnapshot(
            MakeSpan(1, "root"),
            MakeSpan(2, "child", parentId: 1),
            MakeSpan(5, "root2"),
            MakeSpan(3, "child2", parentId: 1),
            MakeSpan(4, "grandchild", parentId: 2),
            MakeSpan(6, "child3", parentId: 5));

        Assert.Equal([1, 2, 3, 4], snapshot.GetSubtree(1).Select(s => s.Id));
        Assert.Equal([2, 4], snapshot.GetSubtree(2).Select(s => s.Id));
        Assert.Equal([5, 6], snapshot.GetSubtree(5).Select(s => s.Id));
        Assert.Empty(snapshot.GetSubtree(99));
    }

    [Fact]
    public void GetSubtree_CyclicParents_Terminates()
    {
        var snapshot = CreateSnapshot(MakeSpan(1, parentId: 2), MakeSpan(2, parentId: 1));

        Assert.Equal([1, 2], snapshot.GetSubtree(1).Select(s => s.Id));
    }

    [Fact]
    public void GetRollups_TotalsPerNameOrderedByTotalDuration()
    {
        var oneMs = Stopwatch.Frequency / 1000;
        var snapshot = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, allocatedBytes: 100, cpuTicks: oneMs * 2),
            MakeSpan(2, "GET", durationMs: 20, allocatedBytes: 200, cpuTicks: oneMs * 3),
            MakeSpan(3, "DB", durationMs: 5, allocatedBytes: 50));

        var rollups = snapshot.GetRollups();

        Assert.Equal(2, rollups.Count);
        Assert.Equal("GET", rollups[0].Name);
        Assert.Equal(2, rollups[0].Count);
        Assert.Equal(TimeSpan.FromMilliseconds(30), rollups[0].TotalDuration);
        Assert.Equal(TimeSpan.FromMilliseconds(5), rollups[0].TotalCpuTime);
        Assert.Equal(300, rollups[0].TotalAllocatedBytes);
        Assert.Equal("DB", rollups[1].Name);
        Assert.Equal(1, rollups[1].Count);
        Assert.Equal(TimeSpan.FromMilliseconds(5), rollups[1].TotalDuration);
        Assert.Equal(TimeSpan.Zero, rollups[1].TotalCpuTime);
        Assert.Equal(50, rollups[1].TotalAllocatedBytes);
        Assert.Empty(CreateSnapshot().GetRollups());
    }

    [Fact]
    public void GetTopConsumers_OrdersByMetric()
    {
        var oneMs = Stopwatch.Frequency / 1000;
        var snapshot = CreateSnapshot(
            MakeSpan(1, durationMs: 10, allocatedBytes: 300, cpuTicks: oneMs * 4),
            MakeSpan(2, durationMs: 30, allocatedBytes: 100, cpuTicks: oneMs * 1),
            MakeSpan(3, durationMs: 20, allocatedBytes: 200, cpuTicks: oneMs * 2));

        Assert.Equal([2, 3, 1], snapshot.GetTopConsumers(SpanCostMetric.Duration, 3).Select(s => s.Id));
        Assert.Equal([1, 3, 2], snapshot.GetTopConsumers(SpanCostMetric.CpuTime, 3).Select(s => s.Id));
        Assert.Equal([1, 3, 2], snapshot.GetTopConsumers(SpanCostMetric.AllocatedBytes, 3).Select(s => s.Id));
        Assert.Equal([2, 3], snapshot.GetTopConsumers(SpanCostMetric.Duration, 2).Select(s => s.Id));
        Assert.Empty(snapshot.GetTopConsumers(SpanCostMetric.Duration, 0));
    }

    [Fact]
    public void GetTopConsumers_InvalidArguments_Throw()
    {
        var snapshot = CreateSnapshot(MakeSpan(1));

        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTopConsumers(SpanCostMetric.Duration, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => snapshot.GetTopConsumers((SpanCostMetric)99, 1));
    }

    [Fact]
    public void GetSnapshot_ContainsCapturedSpans()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Query.Snapshot");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("root", ActivityKind.Server))
        {
            // ReSharper disable once ExplicitCallerInfoArgument
            using (source.StartActivity("child"))
            {
                session.RecordAllocation(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), 512);
            }
        }

        var snapshot = session.GetSnapshot();

        Assert.Equal(Stopwatch.Frequency, snapshot.StopwatchFrequency);
        Assert.Equal(session.GetSpans().Select(s => s.Id), snapshot.Spans.Select(s => s.Id));
        var root = Assert.Single(snapshot.Spans, s => s.Name == "root");
        Assert.Equal(ActivityKind.Server, root.Kind);
        Assert.Equal("SpanBlame.Tests.Query.Snapshot", root.Source);
        var child = Assert.Single(snapshot.Spans, s => s.Name == "child");
        Assert.Equal(root.Id, child.ParentId);
        Assert.Equal(512, child.AllocatedBytes);
    }

    [Fact]
    public void GetSnapshot_IsPointInTime()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Query.PointInTime");
        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("work"))
        {
            session.RecordAllocation(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), 100);
            var snapshot = session.GetSnapshot();
            var captured = Assert.Single(snapshot.Spans);

            session.RecordAllocation(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), 500);

            Assert.Equal(100, captured.AllocatedBytes);
            Assert.Equal(600, Assert.Single(session.GetSpans()).AllocatedBytes);
        }
    }

    [Fact]
    public void ToJson_FromJson_RoundTripsAllFields()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Query.RoundTrip");
        // ReSharper disable once ExplicitCallerInfoArgument
        var root = source.StartActivity("root", ActivityKind.Server);
        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("child"))
        {
            session.RecordAllocation(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), 4096);
        }

        session.RecordCpuSample(OsThread.GetCurrentThreadId(), Stopwatch.GetTimestamp(), Stopwatch.Frequency / 1000);
        root!.Stop();

        var original = session.GetSnapshot();
        var restored = SpanBlameSnapshot.FromJson(original.ToJson());

        AssertSameSpans(original, restored);
        Assert.Equal(original.FindByName("child").Count, restored.FindByName("child").Count);
    }

    [Fact]
    public void SaveLoad_Stream_RoundTrips()
    {
        var original = CreateSnapshot(
            MakeSpan(1, "root", durationMs: 12, allocatedBytes: 256, cpuTicks: Stopwatch.Frequency / 1000),
            MakeSpan(2, "child", parentId: 1, start: 10, end: 20));

        using var stream = new MemoryStream();
        original.Save(stream);
        Assert.True(stream.CanRead);

        stream.Position = 0;
        var restored = SpanBlameSnapshot.Load(stream);

        AssertSameSpans(original, restored);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void SaveLoad_File_RoundTrips()
    {
        var original = CreateSnapshot(
            MakeSpan(1, "root", durationMs: 12, allocatedBytes: 256),
            MakeSpan(2, "child", parentId: 1));
        var path = Path.Combine(Path.GetTempPath(), $"spanblame-{Guid.NewGuid():N}.json");
        try
        {
            original.Save(path);

            var restored = SpanBlameSnapshot.Load(path);

            AssertSameSpans(original, restored);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void SaveLoad_NullArguments_Throw()
    {
        var snapshot = CreateSnapshot();
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => SpanBlameSnapshot.Load((string)null!));
        Assert.Throws<ArgumentNullException>(() => SpanBlameSnapshot.Load((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => snapshot.Save((string)null!));
        Assert.Throws<ArgumentNullException>(() => snapshot.Save((Stream)null!));
    }

    [Fact]
    public void FromJson_EmptySnapshot_RoundTrips()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);

        var restored = SpanBlameSnapshot.FromJson(session.GetSnapshot().ToJson());

        Assert.Empty(restored.Spans);
    }

    [Fact]
    public void FromJson_InvalidInput_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SpanBlameSnapshot.FromJson(null!));
        Assert.Throws<NotSupportedException>(() => SpanBlameSnapshot.FromJson("{\"version\":2,\"spans\":[]}"));
        Assert.Throws<NotSupportedException>(() => SpanBlameSnapshot.FromJson("{}"));
        Assert.Throws<JsonException>(() => SpanBlameSnapshot.FromJson("{"));
    }
}
