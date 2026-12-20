using SpanBlame.Internal;

namespace SpanBlame;

/// <summary>
/// Captures <see cref="System.Diagnostics.Activity"/> spans and the CPU, allocation, and latency cost
/// attributed to them. Query the captured spans with <see cref="GetSpans"/>.
/// </summary>
public sealed class SpanBlameSession : IDisposable
{
    private readonly SpanLedger _ledger;
    private readonly ThreadTimelines _timelines;
    private readonly SpanTracker _tracker;
    private readonly EventPipeCollector? _collector;
    private int _disposed;

    private SpanBlameSession(SpanBlameOptions options)
    {
        _ledger = new SpanLedger();
        _timelines = new ThreadTimelines(capacity: 1024);
        _tracker = new SpanTracker(_ledger, _timelines);
        if (options.CaptureAllocations || options.CaptureCpuSamples)
        {
            _collector = new EventPipeCollector(this, options);
        }
    }

    /// <summary>Starts capturing activity spans and cost in the current process.</summary>
    public static SpanBlameSession Start() => Start(SpanBlameOptions.Default);

    /// <summary>Starts capturing activity spans and cost in the current process with the given options.</summary>
    public static SpanBlameSession Start(SpanBlameOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new SpanBlameSession(options);
    }

    /// <summary>Returns a snapshot of all spans captured so far, ordered by id.</summary>
    public IReadOnlyList<SpanRecord> GetSpans() => _ledger.Snapshot();

    internal void RecordAllocation(int osThreadId, long timestamp, long bytes)
    {
        if (bytes <= 0)
        {
            return;
        }

        var spanId = _timelines.Resolve(osThreadId, timestamp);
        if (spanId != 0)
        {
            _ledger.Get(spanId)?.AddAllocatedBytes(bytes);
        }
    }

    internal void RecordCpuSample(int osThreadId, long timestamp, long ticks)
    {
        if (ticks <= 0)
        {
            return;
        }

        var spanId = _timelines.Resolve(osThreadId, timestamp);
        if (spanId != 0)
        {
            _ledger.Get(spanId)?.AddCpuTicks(ticks);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _collector?.Dispose();
        _tracker.Dispose();
    }
}
