using System.Diagnostics;
using System.Text.Json;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class DiffTests
{
    private static SpanRecord MakeSpan(
        long id,
        string name,
        long parentId = 0,
        double durationMs = 0,
        long allocatedBytes = 0,
        long cpuTicks = 0,
        string source = "TestSource",
        ActivityTraceId traceId = default)
        => new(
            id,
            name,
            source,
            ActivityKind.Internal,
            traceId,
            default,
            parentId,
            0,
            0,
            TimeSpan.FromMilliseconds(durationMs),
            allocatedBytes,
            cpuTicks);

    private static SpanBlameSnapshot CreateSnapshot(params SpanRecord[] spans)
        => new(spans, Stopwatch.Frequency);

    private static SpanBlameDiff CreateDiff()
    {
        var baseline = CreateSnapshot(MakeSpan(1, "GET", durationMs: 10, allocatedBytes: 100));
        var current = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 12, allocatedBytes: 120),
            MakeSpan(2, "cache", durationMs: 1, allocatedBytes: 10));
        return SpanBlameDiff.Compare(baseline, current);
    }

    [Fact]
    public void Compare_ReportsDeltasByIdentityPath()
    {
        var oneMs = Stopwatch.Frequency / 1000;
        var baseline = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, allocatedBytes: 100, cpuTicks: oneMs),
            MakeSpan(2, "db", parentId: 1, durationMs: 5, allocatedBytes: 50, cpuTicks: oneMs * 2));
        var current = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 12, allocatedBytes: 120, cpuTicks: oneMs * 2),
            MakeSpan(2, "db", parentId: 1, durationMs: 4, allocatedBytes: 40, cpuTicks: oneMs),
            MakeSpan(3, "cache", parentId: 1, durationMs: 1, allocatedBytes: 10));

        var diff = SpanBlameDiff.Compare(baseline, current);

        Assert.Equal(["GET", "GET > cache", "GET > db"], diff.Entries.Select(e => e.Identity));

        var get = diff.Entries[0];
        Assert.Equal(new SpanCost(1, TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(1), 100), get.Baseline);
        Assert.Equal(new SpanCost(1, TimeSpan.FromMilliseconds(12), TimeSpan.FromMilliseconds(2), 120), get.Current);
        Assert.Equal(0, get.CountDelta);
        Assert.Equal(TimeSpan.FromMilliseconds(2), get.DurationDelta);
        Assert.Equal(TimeSpan.FromMilliseconds(1), get.CpuTimeDelta);
        Assert.Equal(20, get.AllocatedBytesDelta);

        var cache = diff.Entries[1];
        Assert.Equal(default, cache.Baseline);
        Assert.Equal(1, cache.CountDelta);
        Assert.Equal(TimeSpan.FromMilliseconds(1), cache.DurationDelta);
        Assert.Equal(10, cache.AllocatedBytesDelta);

        var db = diff.Entries[2];
        Assert.Equal(TimeSpan.FromMilliseconds(-1), db.DurationDelta);
        Assert.Equal(TimeSpan.FromMilliseconds(-1), db.CpuTimeDelta);
        Assert.Equal(-10, db.AllocatedBytesDelta);
    }

    [Fact]
    public void Compare_AggregatesDuplicateIdentities()
    {
        var baseline = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, allocatedBytes: 100),
            MakeSpan(2, "GET", durationMs: 20, allocatedBytes: 200));
        var current = CreateSnapshot(MakeSpan(1, "GET", durationMs: 15, allocatedBytes: 50));

        var entry = Assert.Single(SpanBlameDiff.Compare(baseline, current).Entries);

        Assert.Equal("GET", entry.Identity);
        Assert.Equal(new SpanCost(2, TimeSpan.FromMilliseconds(30), TimeSpan.Zero, 300), entry.Baseline);
        Assert.Equal(new SpanCost(1, TimeSpan.FromMilliseconds(15), TimeSpan.Zero, 50), entry.Current);
        Assert.Equal(-1, entry.CountDelta);
        Assert.Equal(TimeSpan.FromMilliseconds(-15), entry.DurationDelta);
        Assert.Equal(-250, entry.AllocatedBytesDelta);
    }

    [Fact]
    public void Compare_DeepHierarchy_UsesFullAncestryPath()
    {
        var baseline = CreateSnapshot(MakeSpan(1, "root", durationMs: 10));
        var current = CreateSnapshot(
            MakeSpan(1, "root", durationMs: 10),
            MakeSpan(2, "mid", parentId: 1, durationMs: 5),
            MakeSpan(3, "leaf", parentId: 2, durationMs: 1));

        var diff = SpanBlameDiff.Compare(baseline, current);

        Assert.Contains(diff.Entries, e => e.Identity == "root > mid > leaf" && e.CountDelta == 1);
        Assert.Contains(diff.Entries, e => e.Identity == "root > mid" && e.CountDelta == 1);
    }

    [Fact]
    public void Compare_MissingParent_StartsPathAtSpan()
    {
        var snapshot = CreateSnapshot(MakeSpan(1, "orphan", parentId: 999, durationMs: 2));

        var entry = Assert.Single(SpanBlameDiff.Compare(CreateSnapshot(), snapshot).Entries);

        Assert.Equal("orphan", entry.Identity);
        Assert.Equal(1, entry.CountDelta);
    }

    [Fact]
    public void Compare_CyclicParents_Terminates()
    {
        var snapshot = CreateSnapshot(MakeSpan(1, "a", parentId: 2), MakeSpan(2, "b", parentId: 1));

        var diff = SpanBlameDiff.Compare(snapshot, snapshot);

        Assert.Equal(2, diff.Entries.Count);
        Assert.All(diff.Entries, e => Assert.Equal(TimeSpan.Zero, e.DurationDelta));
    }

    [Fact]
    public void Compare_EmptySnapshots_ReturnsNoEntries()
    {
        var diff = SpanBlameDiff.Compare(CreateSnapshot(), CreateSnapshot());

        Assert.Empty(diff.Entries);
    }

    [Fact]
    public void Compare_NullArguments_Throw()
    {
        var snapshot = CreateSnapshot();

        Assert.Throws<ArgumentNullException>(() => SpanBlameDiff.Compare(null!, snapshot));
        Assert.Throws<ArgumentNullException>(() => SpanBlameDiff.Compare(snapshot, null!));
    }

    [Fact]
    public void Compare_LoadedRuns_DiffByIdentity()
    {
        var baseline = SpanBlameSnapshot.FromJson(CreateSnapshot(MakeSpan(1, "work", durationMs: 10)).ToJson());
        var current = SpanBlameSnapshot.FromJson(CreateSnapshot(MakeSpan(7, "work", durationMs: 25)).ToJson());

        var entry = Assert.Single(SpanBlameDiff.Compare(baseline, current).Entries);

        Assert.Equal("work", entry.Identity);
        Assert.Equal(TimeSpan.FromMilliseconds(15), entry.DurationDelta);
    }

    [Fact]
    public void Compare_SourceIdentity_SeparatesSameNameAcrossSources()
    {
        var baseline = CreateSnapshot(
            MakeSpan(1, "query", durationMs: 5, source: "Npgsql"),
            MakeSpan(2, "query", durationMs: 8, source: "Redis"));
        var current = CreateSnapshot(
            MakeSpan(1, "query", durationMs: 7, source: "Npgsql"),
            MakeSpan(2, "query", durationMs: 8, source: "Redis"));

        var diff = SpanBlameDiff.Compare(baseline, current, SpanIdentityParts.NamePath | SpanIdentityParts.Source);

        Assert.Equal(["Npgsql:query", "Redis:query"], diff.Entries.Select(e => e.Identity));
        Assert.Equal(TimeSpan.FromMilliseconds(2), diff.Entries[0].DurationDelta);
        Assert.Equal(TimeSpan.Zero, diff.Entries[1].DurationDelta);
    }

    [Fact]
    public void Compare_SourceOnlyIdentity_UsesSourcePath()
    {
        var snapshot = CreateSnapshot(
            MakeSpan(1, "root", source: "Web"),
            MakeSpan(2, "db", parentId: 1, source: "Npgsql"));

        var diff = SpanBlameDiff.Compare(CreateSnapshot(), snapshot, SpanIdentityParts.Source);

        Assert.Equal(["Web", "Web > Npgsql"], diff.Entries.Select(e => e.Identity));
    }

    [Fact]
    public void Compare_TraceIdIdentity_AggregatesWholeTrace()
    {
        var traceA = ActivityTraceId.CreateFromString("00000000000000000000000000000001".AsSpan());
        var traceB = ActivityTraceId.CreateFromString("00000000000000000000000000000002".AsSpan());
        var baseline = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, traceId: traceA),
            MakeSpan(2, "db", parentId: 1, durationMs: 5, traceId: traceA),
            MakeSpan(3, "GET", durationMs: 20, traceId: traceB));
        var current = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 12, traceId: traceA),
            MakeSpan(2, "db", parentId: 1, durationMs: 7, traceId: traceA),
            MakeSpan(3, "GET", durationMs: 20, traceId: traceB));

        var diff = SpanBlameDiff.Compare(baseline, current, SpanIdentityParts.TraceId);

        Assert.Equal([traceA.ToHexString(), traceB.ToHexString()], diff.Entries.Select(e => e.Identity));
        var a = diff.Entries[0];
        Assert.Equal(2, a.Baseline.Count);
        Assert.Equal(2, a.Current.Count);
        Assert.Equal(TimeSpan.FromMilliseconds(19), a.Current.Duration);
        Assert.Equal(TimeSpan.FromMilliseconds(4), a.DurationDelta);
        Assert.Equal(TimeSpan.Zero, diff.Entries[1].DurationDelta);
    }

    [Fact]
    public void Compare_TraceIdAndNamePathIdentity_PrefixesTrace()
    {
        var trace = ActivityTraceId.CreateFromString("0000000000000000000000000000000a".AsSpan());
        var baseline = CreateSnapshot(MakeSpan(1, "GET", durationMs: 10, traceId: trace));
        var current = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, traceId: trace),
            MakeSpan(2, "db", parentId: 1, durationMs: 3, traceId: trace));

        var diff = SpanBlameDiff.Compare(baseline, current, SpanIdentityParts.TraceId | SpanIdentityParts.NamePath);

        Assert.Equal(
            [$"{trace.ToHexString()} > GET > db", $"{trace.ToHexString()} > GET"],
            diff.Entries.Select(e => e.Identity));
    }

    [Fact]
    public void Compare_InvalidIdentityParts_Throw()
    {
        var snapshot = CreateSnapshot();

        Assert.Throws<ArgumentOutOfRangeException>(() => SpanBlameDiff.Compare(snapshot, snapshot, default));
        Assert.Throws<ArgumentOutOfRangeException>(() => SpanBlameDiff.Compare(snapshot, snapshot, (SpanIdentityParts)8));
    }

    [Fact]
    public void ToJson_FromJson_RoundTripsEntries()
    {
        var oneMs = Stopwatch.Frequency / 1000;
        var baseline = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 10, allocatedBytes: 100, cpuTicks: oneMs),
            MakeSpan(2, "db", parentId: 1, durationMs: 5, allocatedBytes: 50));
        var current = CreateSnapshot(
            MakeSpan(1, "GET", durationMs: 12, allocatedBytes: 120, cpuTicks: oneMs * 2),
            MakeSpan(2, "db", parentId: 1, durationMs: 4, allocatedBytes: 40));
        var original = SpanBlameDiff.Compare(baseline, current);

        var restored = SpanBlameDiff.FromJson(original.ToJson());

        Assert.Equal(original.Entries, restored.Entries);
    }

    [Fact]
    public void SaveLoad_Stream_RoundTrips()
    {
        var original = CreateDiff();
        using var stream = new MemoryStream();

        original.Save(stream);
        Assert.True(stream.CanRead);
        stream.Position = 0;

        var restored = SpanBlameDiff.Load(stream);

        Assert.Equal(original.Entries, restored.Entries);
        Assert.True(stream.CanRead);
    }

    [Fact]
    public void SaveLoad_File_RoundTrips()
    {
        var original = CreateDiff();
        var path = Path.Combine(Path.GetTempPath(), $"spanblame-diff-{Guid.NewGuid():N}.json");
        try
        {
            original.Save(path);

            var restored = SpanBlameDiff.Load(path);

            Assert.Equal(original.Entries, restored.Entries);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void FromJson_EmptyDiff_RoundTrips()
    {
        var diff = SpanBlameDiff.Compare(CreateSnapshot(), CreateSnapshot());

        var restored = SpanBlameDiff.FromJson(diff.ToJson());

        Assert.Empty(restored.Entries);
    }

    [Fact]
    public void FromJson_InvalidInput_Throws()
    {
        Assert.Throws<ArgumentNullException>(() => SpanBlameDiff.FromJson(null!));
        Assert.Throws<NotSupportedException>(() => SpanBlameDiff.FromJson("{\"version\":2,\"entries\":[]}"));
        Assert.Throws<NotSupportedException>(() => SpanBlameDiff.FromJson("{}"));
        Assert.Throws<JsonException>(() => SpanBlameDiff.FromJson("{"));
    }

    [Fact]
    public void SaveLoad_NullArguments_Throw()
    {
        var diff = CreateDiff();
        using var stream = new MemoryStream();

        Assert.Throws<ArgumentNullException>(() => SpanBlameDiff.Load((string)null!));
        Assert.Throws<ArgumentNullException>(() => SpanBlameDiff.Load((Stream)null!));
        Assert.Throws<ArgumentNullException>(() => diff.Save((string)null!));
        Assert.Throws<ArgumentNullException>(() => diff.Save((Stream)null!));
    }
}
