using System.Diagnostics;
using SpanBlame.Internal;

namespace SpanBlame;

/// <summary>
/// Captures <see cref="System.Diagnostics.Activity"/> spans and the CPU, allocation, and latency cost
/// attributed to them. Query the captured spans with <see cref="GetSpans"/>.
/// </summary>
public sealed class SpanBlameSession : IDisposable
{
    // The budget is evaluated only after the session has run this long, so a startup burst of
    // callbacks cannot trip the guard before the overhead ratio means anything.
    private static readonly long _sGuardMinWindowTicks = Stopwatch.Frequency / 4;

    private readonly SpanLedger _ledger;
    private readonly ThreadTimelines _timelines;
    private readonly SpanTracker _tracker;
    private readonly EventPipeCollector? _collector;
    private readonly long _startTimestamp;
    private readonly double? _maxOverheadPercent;
    private long _selfOverheadTicks;
    private int _overheadBudgetExceeded;
    private int _disposed;

    private SpanBlameSession(SpanBlameOptions options)
    {
        _startTimestamp = Stopwatch.GetTimestamp();
        _maxOverheadPercent = options.MaxOverheadPercent;
        _ledger = new SpanLedger();
        _timelines = new ThreadTimelines(capacity: 1024);
        _tracker = new SpanTracker(this, _ledger, _timelines);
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
        if (options.MaxOverheadPercent is { } budget && (double.IsNaN(budget) || budget < 0))
        {
            throw new ArgumentOutOfRangeException(nameof(options), budget, "MaxOverheadPercent must be zero or positive.");
        }

        return new SpanBlameSession(options);
    }

    /// <summary>Returns a snapshot of all spans captured so far, ordered by id.</summary>
    public IReadOnlyList<SpanRecord> GetSpans() => _ledger.Snapshot();

    /// <summary>Returns a point-in-time snapshot of all spans captured so far for querying and serialization.</summary>
    public SpanBlameSnapshot GetSnapshot()
        => new([.. _ledger.Snapshot().Select(static record => record.Copy())], Stopwatch.Frequency);

    /// <summary>
    /// Time spent inside SpanBlame's own callbacks (span start/stop, execution-context tracking, and
    /// EventPipe event handling) during this session. Measured only while the overhead guard is
    /// enabled via <see cref="SpanBlameOptions.MaxOverheadPercent"/>; otherwise zero.
    /// </summary>
    public TimeSpan SelfOverhead
        => TimeSpan.FromSeconds((double)Interlocked.Read(ref _selfOverheadTicks) / Stopwatch.Frequency);

    /// <summary>
    /// True when <see cref="SelfOverhead"/> exceeded <see cref="SpanBlameOptions.MaxOverheadPercent"/>
    /// and capture was stopped.
    /// </summary>
    public bool OverheadBudgetExceeded => Volatile.Read(ref _overheadBudgetExceeded) != 0;

    internal bool CaptureStopped => Volatile.Read(ref _disposed) != 0 || OverheadBudgetExceeded;

    internal long BeginCallback() => _maxOverheadPercent.HasValue ? Stopwatch.GetTimestamp() : 0;

    internal void EndCallback(long startTimestamp)
    {
        if (_maxOverheadPercent is not { } budget)
        {
            return;
        }

        var total = Interlocked.Add(ref _selfOverheadTicks, Stopwatch.GetTimestamp() - startTimestamp);
        if (Volatile.Read(ref _overheadBudgetExceeded) != 0)
        {
            return;
        }

        var sessionElapsed = Stopwatch.GetTimestamp() - _startTimestamp;
        if (sessionElapsed >= _sGuardMinWindowTicks
            && total * 100.0 > budget * sessionElapsed
            && Interlocked.Exchange(ref _overheadBudgetExceeded, 1) == 0)
        {
            // Stop the EventPipe session off the callback thread; it blocks on reader shutdown.
            ThreadPool.UnsafeQueueUserWorkItem(static session => ((SpanBlameSession)session!)._collector?.Dispose(), this);
        }
    }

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
