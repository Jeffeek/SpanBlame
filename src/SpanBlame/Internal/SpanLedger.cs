using System.Collections.Concurrent;
using System.Diagnostics;

namespace SpanBlame.Internal;

internal sealed class SpanLedger
{
    private readonly ConcurrentDictionary<long, SpanRecord> _records = new();
    private long _nextId;

    public SpanRecord Create(Activity activity, long parentId, long startTimestamp)
    {
        var id = Interlocked.Increment(ref _nextId);
        var record = new SpanRecord(id, activity, parentId, startTimestamp);
        _records[id] = record;
        return record;
    }

    public static void Complete(SpanRecord record, long endTimestamp)
    {
        record.EndTimestamp = endTimestamp;
        var elapsed = endTimestamp - record.StartTimestamp;
        record.Duration = TimeSpan.FromSeconds((double)elapsed / Stopwatch.Frequency);
    }

    public SpanRecord? Get(long id) => _records.TryGetValue(id, out var record) ? record : null;

    public IReadOnlyList<SpanRecord> Snapshot() => [.. _records.Values.OrderBy(static r => r.Id)];
}
