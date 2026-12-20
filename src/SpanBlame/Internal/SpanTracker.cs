using System.Collections.Concurrent;
using System.Diagnostics;

namespace SpanBlame.Internal;

/// <summary>
/// Tracks <see cref="Activity"/> start/stop and mirrors <see cref="Activity.Current"/> into a
/// parallel <see cref="AsyncLocal{T}"/> whose value-changed callback fires on every execution-context
/// switch. That callback is what makes attribution follow a span across async thread hops:
/// <see cref="Activity.CurrentChanged"/> only fires on explicit assignments, not on context switches.
/// </summary>
internal sealed class SpanTracker : IDisposable
{
    private readonly SpanBlameSession _session;
    private readonly SpanLedger _ledger;
    private readonly ThreadTimelines _timelines;
    private readonly AsyncLocal<SpanState?> _current;
    private readonly ConcurrentDictionary<Activity, SpanState> _states = new();
    private readonly ActivityListener _listener;
    private int _disposed;

    public SpanTracker(SpanBlameSession session, SpanLedger ledger, ThreadTimelines timelines)
    {
        _session = session;
        _ledger = ledger;
        _timelines = timelines;
        _current = new AsyncLocal<SpanState?>(OnCurrentChanged);
        _listener = new ActivityListener
        {
            ShouldListenTo = static _ => true,
            Sample = SampleActivity,
            SampleUsingParentId = SampleUsingParentId,
            ActivityStarted = OnActivityStarted,
            ActivityStopped = OnActivityStopped,
        };
        ActivitySource.AddActivityListener(_listener);
        Activity.CurrentChanged += OnActivityCurrentChanged;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Activity.CurrentChanged -= OnActivityCurrentChanged;
        _listener.Dispose();
    }

    private ActivitySamplingResult SampleActivity(ref ActivityCreationOptions<ActivityContext> _)
        => _session.CaptureStopped ? ActivitySamplingResult.None : ActivitySamplingResult.AllData;

    private ActivitySamplingResult SampleUsingParentId(ref ActivityCreationOptions<string> _)
        => _session.CaptureStopped ? ActivitySamplingResult.None : ActivitySamplingResult.AllData;

    private void OnActivityStarted(Activity activity)
    {
        if (_session.CaptureStopped)
        {
            return;
        }

        var start = _session.BeginCallback();
        var parentState = _current.Value;
        var record = _ledger.Create(activity, parentState?.Record.Id ?? 0, Stopwatch.GetTimestamp());
        var state = new SpanState(activity, record, parentState);
        _states[activity] = state;
        _session.EndCallback(start);
        _current.Value = state;
    }

    private void OnActivityStopped(Activity activity)
    {
        if (_session.CaptureStopped || !_states.TryRemove(activity, out var state))
        {
            return;
        }

        var start = _session.BeginCallback();
        SpanLedger.Complete(state.Record, Stopwatch.GetTimestamp());
        _session.EndCallback(start);
        if (ReferenceEquals(_current.Value, state))
        {
            _current.Value = state.Parent;
        }
    }

    private void OnActivityCurrentChanged(object? sender, ActivityChangedEventArgs e)
    {
        if (_session.CaptureStopped || ReferenceEquals(_current.Value?.Activity, e.Current))
        {
            return;
        }

        for (var activity = e.Current; activity is not null; activity = activity.Parent)
        {
            if (_states.TryGetValue(activity, out var state))
            {
                _current.Value = state;
                return;
            }
        }

        _current.Value = null;
    }

    private void OnCurrentChanged(AsyncLocalValueChangedArgs<SpanState?> args)
    {
        if (_session.CaptureStopped)
        {
            return;
        }

        var timestamp = Stopwatch.GetTimestamp();
        var start = _session.BeginCallback();
        _timelines.Record(OsThread.GetCurrentThreadId(), timestamp, args.CurrentValue?.Record.Id ?? 0);
        _session.EndCallback(start);
    }

    private sealed class SpanState(Activity activity, SpanRecord record, SpanState? parent)
    {
        public Activity Activity { get; } = activity;

        public SpanRecord Record { get; } = record;

        public SpanState? Parent { get; } = parent;
    }
}
