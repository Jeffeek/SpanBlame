using System.Collections.Concurrent;

namespace SpanBlame.Internal;

/// <summary>
/// Per-thread timelines of "which span was active on this thread at time t".
/// Written by the thread whose execution context changed; read by the EventPipe consumer.
/// </summary>
internal sealed class ThreadTimelines
{
    private readonly ConcurrentDictionary<int, ThreadTimeline> _byThread = new();
    private readonly int _capacity;

    public ThreadTimelines(int capacity) => _capacity = capacity;

    public void Record(int osThreadId, long timestamp, long spanId)
        => _byThread.GetOrAdd(osThreadId, id => new ThreadTimeline(_capacity)).Record(timestamp, spanId);

    public long Resolve(int osThreadId, long timestamp)
        => _byThread.TryGetValue(osThreadId, out var timeline) ? timeline.Resolve(timestamp) : 0;
}

/// <summary>
/// Bounded ring of span transitions for one thread, ordered by monotonic timestamp.
/// </summary>
/// <remarks>
/// ponytail: fixed-capacity ring per thread; transitions older than the ring are lost.
/// If EventPipe buffer latency ever exceeds the ring window, raise the capacity or switch to
/// a time-bounded buffer.
/// </remarks>
internal sealed class ThreadTimeline
{
    private readonly Lock _gate = new();
    private readonly long[] _timestamps;
    private readonly long[] _spanIds;
    private int _next;
    private int _count;

    public ThreadTimeline(int capacity)
    {
        _timestamps = new long[capacity];
        _spanIds = new long[capacity];
    }

    public void Record(long timestamp, long spanId)
    {
        lock (_gate)
        {
            _timestamps[_next] = timestamp;
            _spanIds[_next] = spanId;
            _next = (_next + 1) % _timestamps.Length;
            if (_count < _timestamps.Length)
            {
                _count++;
            }
        }
    }

    public long Resolve(long timestamp)
    {
        lock (_gate)
        {
            var lo = 0;
            var hi = _count - 1;
            var found = -1;
            while (lo <= hi)
            {
                var mid = (lo + hi) >>> 1;
                if (TimestampAt(mid) <= timestamp)
                {
                    found = mid;
                    lo = mid + 1;
                }
                else
                {
                    hi = mid - 1;
                }
            }

            return found < 0 ? 0 : _spanIds[IndexAt(found)];
        }
    }

    private int IndexAt(int logical) => (_next - _count + logical + _timestamps.Length) % _timestamps.Length;

    private long TimestampAt(int logical) => _timestamps[IndexAt(logical)];
}
