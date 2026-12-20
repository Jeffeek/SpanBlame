# Span attribution design

Attribute CPU time, allocated bytes, and wall latency to `Activity` spans across async thread hops.

## Verified runtime behavior

These were checked against the .NET runtime source and by tests in `tests/SpanBlame.Tests`:

- `Activity.CurrentChanged` fires only from `Activity.SetCurrent` (start, stop, manual assignment). It does **not** fire when an execution context is restored on another thread, so it cannot track async hops.
- A custom `AsyncLocal<T>` value-changed callback fires on every execution-context switch, with `ThreadContextChanged = true` when a thread enters or leaves a work item. This is the hook for thread-to-span tracking.
- `Activity.Start()` calls `SetCurrent(this)` before `ActivityStarted`; `Activity.Stop()` calls `ActivityStopped` before restoring `Current`.
- `GCAllocationTick` is emitted at **Verbose** level (event ID 10, version 4, GC keyword `0x1`). TraceEvent does not map the current template, so the payload is read directly (`AllocationAmount64` at offset 10 for version >= 2).
- The sample profiler provider is `Microsoft-DotNETCore-SampleProfiler` (GUID `3c530d44-97ae-513a-1e6d-783e8f8e03a9`); TraceEvent surfaces it under an unresolved provider name, so it is matched by GUID. Each sample is charged as 1 ms.
- EventPipe events carry the OS thread id and a QPC timestamp in the same domain as `Stopwatch.GetTimestamp()`.

## Model

1. **Span capture.** `ActivityListener` captures every activity (`Sample`/`SampleUsingParentId` -> `AllData`). `ActivityStarted` creates a `SpanRecord` in the ledger; `ActivityStopped` completes it with a monotonic QPC duration.
2. **Thread timeline.** `SpanTracker` keeps a parallel `AsyncLocal<SpanState?>` mirror. `ActivityStarted` pushes a state, `ActivityStopped` pops to its parent, and `Activity.CurrentChanged` re-syncs the mirror on manual `Activity.Current` assignments. Every mirror change records `(timestamp, osThreadId, spanId)` into a per-thread ring (`ThreadTimelines`, capacity 1024).
3. **Join.** `EventPipeCollector` runs an in-process EventPipe session on a background thread. For each allocation tick or CPU sample it resolves `(threadId, timestamp)` to the last timeline transition at or before the timestamp, then adds bytes/ticks to that span record.
4. **Unattributed cost.** Threads with no active tracked span, and events before a thread's first transition, resolve to 0 and are dropped.
5. **Opt-in.** Nothing runs until `SpanBlameSession.Start`. `SpanBlameOptions` can disable allocation capture or CPU sampling; disabling both avoids EventPipe entirely.
6. **Overhead guard.** Opt-in through `SpanBlameOptions.MaxOverheadPercent`. When set, the time spent inside SpanBlame's own callbacks (span start/stop, execution-context tracking, and EventPipe event handling) is accumulated and exposed as `SpanBlameSession.SelfOverhead`. If that time exceeds the configured percentage of the session's wall-clock time, capture stops (`OverheadBudgetExceeded` becomes true): tracker callbacks and the EventPipe handler return immediately, the listener reports `None` to sampling, and the EventPipe session is stopped off the callback thread. The ratio is evaluated only after the session has run 250 ms, so a startup burst of callbacks cannot trip the guard. With the default (`null`), the guard and its measurement add no cost.

## Known ceilings

- Per-thread timeline ring holds 1024 transitions; older entries are overwritten if the EventPipe backlog exceeds it.
- Timeline entries are not pruned per exited OS thread.
- The ledger does not evict records yet (unbounded within a session).
- CPU samples are statistical and assume a 1 ms sample interval.
- `Activity.Current` assignments are handled through `CurrentChanged`; nested activities created with an explicit non-current parent context attribute to the ambient mirror.
- `SelfOverhead` covers SpanBlame's own callbacks only; runtime-side EventPipe sampling cost is not included and is controlled by `CaptureAllocations` / `CaptureCpuSamples`.
- When the overhead guard trips, spans started before the trip keep their partial cost and are never completed with an end timestamp.
