using System.Buffers.Binary;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using Microsoft.Diagnostics.NETCore.Client;
using Microsoft.Diagnostics.Tracing;

namespace SpanBlame.Internal;

/// <summary>
/// Consumes an in-process EventPipe session: GC allocation ticks and CPU samples.
/// Events carry the allocating/sampled OS thread id and a QPC timestamp, which
/// <see cref="SpanBlameSession"/> resolves against the per-thread span timelines.
/// </summary>
/// <remarks>
/// Events are matched by provider GUID and event id rather than through
/// <c>EventPipeEventSource.Clr</c>: the ClrTraceEventParser does not map the newer
/// event versions the runtime emits (GCAllocationTick is V4).
/// </remarks>
internal sealed class EventPipeCollector : IDisposable
{
    private const string _runtimeProviderName = "Microsoft-Windows-DotNETRuntime";
    private const string _sampleProfilerProviderName = "Microsoft-DotNETCore-SampleProfiler";
    private const long _gcKeyword = 0x1;
    private const int _gcAllocationTickEventId = 10;

    private static readonly Guid _sRuntimeProviderGuid = new("e13c0d23-ccbc-4e12-931b-d9cc2eee27e4");
    private static readonly Guid _sSampleProfilerProviderGuid = new("3c530d44-97ae-513a-1e6d-783e8f8e03a9");

    // The sample profiler fires roughly once per millisecond; each sample is charged as that interval.
    private static readonly long _sSampleIntervalTicks = Stopwatch.Frequency / 1000;

    private readonly SpanBlameSession _session;
    private readonly EventPipeSession _eventPipeSession;
    private readonly EventPipeEventSource _source;
    private readonly Thread _reader;
    private readonly bool _captureAllocations;
    private readonly bool _captureCpuSamples;
    private int _disposed;

    public EventPipeCollector(SpanBlameSession session, SpanBlameOptions options)
    {
        _session = session;
        _captureAllocations = options.CaptureAllocations;
        _captureCpuSamples = options.CaptureCpuSamples;

        var providers = new List<EventPipeProvider>(2);
        if (_captureAllocations)
        {
            // GCAllocationTick is emitted at Verbose level; Informational filters it out.
            providers.Add(new EventPipeProvider(_runtimeProviderName, EventLevel.Verbose, keywords: _gcKeyword));
        }

        if (_captureCpuSamples)
        {
            providers.Add(new EventPipeProvider(_sampleProfilerProviderName, EventLevel.Informational, keywords: 0));
        }

        var client = new DiagnosticsClient(Environment.ProcessId);
        _eventPipeSession = client.StartEventPipeSession(providers, requestRundown: false, circularBufferMB: options.EventPipeBufferMb);
        _source = new EventPipeEventSource(_eventPipeSession.EventStream);
        _source.AllEvents += OnAnyEvent;

        _reader = new Thread(ReadLoop)
        {
            IsBackground = true,
            Name = "SpanBlame.EventPipe",
        };
        _reader.Start();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        try
        {
            _eventPipeSession.Stop();
        }
        catch (Exception)
        {
            // The session may already be stopped if the runtime is shutting down.
        }

        _reader.Join(TimeSpan.FromSeconds(5));
        _source.Dispose();
        _eventPipeSession.Dispose();
    }

    private void ReadLoop()
    {
        try
        {
            _source.Process();
        }
        catch (Exception)
        {
            // Stopping the session tears down the stream; the reader exits quietly.
        }
    }

    private void OnAnyEvent(TraceEvent data)
    {
        // Guard trips stop attribution immediately; session disposal still drains buffered events.
        if (_session.OverheadBudgetExceeded)
        {
            return;
        }

        var start = _session.BeginCallback();
        if (_captureAllocations
            && data.ProviderGuid == _sRuntimeProviderGuid
            && (int)data.ID == _gcAllocationTickEventId)
        {
            var bytes = ReadAllocationBytes(data);
            if (bytes > 0)
            {
                _session.RecordAllocation(data.ThreadID, GetTimestampQpc(data), bytes);
            }
        }
        else if (_captureCpuSamples
            && (data.ProviderGuid == _sSampleProfilerProviderGuid
                || string.Equals(data.ProviderName, _sampleProfilerProviderName, StringComparison.Ordinal)))
        {
            _session.RecordCpuSample(data.ThreadID, GetTimestampQpc(data), _sSampleIntervalTicks);
        }

        _session.EndCallback(start);
    }

    private static long ReadAllocationBytes(TraceEvent data)
    {
        // TraceEvent does not map the runtime's current GCAllocationTick template, so read the
        // payload layout directly from the ETW manifest (GCAllocationTick_V2..V4):
        // AllocationAmount(u32), AllocationKind(u32), ClrInstanceID(u16), AllocationAmount64(u64).
        var payload = data.EventData();
        if (data.Version >= 2)
        {
            return payload.Length >= 18 ? BinaryPrimitives.ReadInt64LittleEndian(payload.AsSpan(10)) : 0;
        }

        return payload.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(payload) : 0;
    }

    private static long GetTimestampQpc(TraceEvent data)
    {
#pragma warning disable CS0618 // The raw QPC timestamp is what matches Stopwatch.GetTimestamp(); TimeStampRelativeMSec is session-relative.
        return data.TimeStampQPC;
#pragma warning restore CS0618
    }
}
