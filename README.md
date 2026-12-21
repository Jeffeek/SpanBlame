# SpanBlame

[![CI](https://github.com/Jeffeek/SpanBlame/actions/workflows/ci.yml/badge.svg)](https://github.com/Jeffeek/SpanBlame/actions/workflows/ci.yml)
[![Release](https://github.com/Jeffeek/SpanBlame/actions/workflows/release.yml/badge.svg)](https://github.com/Jeffeek/SpanBlame/actions/workflows/release.yml)
[![codecov](https://codecov.io/gh/Jeffeek/SpanBlame/branch/main/graph/badge.svg)](https://codecov.io/gh/Jeffeek/SpanBlame/branch/main/graph/badge.svg)

In-process cost-attribution ledger for .NET. SpanBlame charges CPU time, allocated bytes, and wall-clock latency to `Activity` spans, follows a span across async thread hops through an in-process EventPipe session, lets you query the ledger at runtime, and diffs two runs to show why something got slow.

Targets net10.0 and net11.0. Native AOT compatible.

## Install

```bash
dotnet add package SpanBlame
```

## Usage

Capture is opt-in: nothing is captured until `SpanBlameSession.Start()` is called.

```csharp
using System.Diagnostics;
using SpanBlame;

using var source = new ActivitySource("MyApp");
using var session = SpanBlameSession.Start();

using (source.StartActivity("GET /orders", ActivityKind.Server))
{
    await DoWorkAsync(); // cost follows the span across awaits and Task.Run hops
}

var snapshot = session.GetSnapshot();
```

Every activity is captured (`ActivityListener` with `AllData` sampling). Allocation ticks (`GCAllocationTick`) and CPU samples (sample profiler) come from an in-process EventPipe session; each event is resolved against a per-thread timeline of active spans, so cost on a thread-pool thread after an `await` still lands on the span that started the async flow.

### Options

```csharp
using var session = SpanBlameSession.Start(new SpanBlameOptions
{
    CaptureAllocations = true,   // GCAllocationTick via EventPipe
    CaptureCpuSamples = true,    // sample profiler via EventPipe
    EventPipeBufferMB = 64,      // EventPipe circular buffer size
    MaxOverheadPercent = 1.0,    // optional overhead budget, null by default (off)
});
```

Disabling both `CaptureAllocations` and `CaptureCpuSamples` skips EventPipe entirely and only captures spans and latency.

### Querying a run

`SpanBlameSession.GetSnapshot()` returns a point-in-time `SpanBlameSnapshot` (spans are copied, so later events do not change it):

```csharp
var snapshot = session.GetSnapshot();

IReadOnlyList<SpanRecord> byName = snapshot.FindByName("db.query");
IReadOnlyList<SpanRecord> inRange = snapshot.FindInTimeRange(startTimestamp, endTimestamp);
IReadOnlyList<SpanRecord> subtree = snapshot.GetSubtree(rootSpan.Id);
IReadOnlyList<SpanRollup> rollups = snapshot.GetRollups();                  // totals per span name
IReadOnlyList<SpanRecord> top = snapshot.GetTopConsumers(SpanCostMetric.AllocatedBytes, 10);
```

`SpanCostMetric` is `Duration`, `CpuTime`, or `AllocatedBytes`. Timestamps are `Stopwatch.GetTimestamp()` ticks; `Duration` and `CpuTime` are portable `TimeSpan` values.

### Snapshots and files

Snapshots round-trip through a versioned, camelCase JSON document:

```csharp
string json = snapshot.ToJson();
SpanBlameSnapshot loaded = SpanBlameSnapshot.FromJson(json);

snapshot.Save("baseline.json");               // file path
snapshot.Save(stream);                        // caller-owned stream, left open
SpanBlameSnapshot fromFile = SpanBlameSnapshot.Load("baseline.json");
SpanBlameSnapshot fromStream = SpanBlameSnapshot.Load(stream);
```

### Run-to-run diff

`SpanBlameDiff.Compare(baseline, current)` aggregates both runs by span identity and reports deltas for count, duration, CPU time, and allocated bytes. Entries are ordered by duration delta descending: positive deltas are regressions, negative deltas are improvements.

```csharp
var diff = SpanBlameDiff.Compare(baseline, current);

foreach (var entry in diff.Entries)
{
    Console.WriteLine($"{entry.Identity}: {entry.DurationDelta.TotalMilliseconds:+0.0;-0.0} ms, {entry.AllocatedBytesDelta:+#;-#} B");
}

// Diff JSON, streams, and files use the same pattern as snapshots.
diff.Save("diff.json");
var loadedDiff = SpanBlameDiff.Load("diff.json");
```

By default the identity is the ancestry path of span names (`"GET /orders > db.query"`). `SpanIdentityParts` selects other key fields:

| Parts | Identity example |
|---|---|
| `NamePath` (default) | `GET /orders > db.query` |
| `NamePath \| Source` | `Web:GET /orders > Npgsql:db.query` |
| `Source` | `Web > Npgsql` |
| `TraceId` | `4bf92f3577b34da6a3ce929d0e0e4736` (whole trace aggregated) |
| `TraceId \| NamePath` | `4bf92f3577b34da6a3ce929d0e0e4736 > GET /orders > db.query` |

```csharp
var perTrace = SpanBlameDiff.Compare(baseline, current, SpanIdentityParts.TraceId);
var perSource = SpanBlameDiff.Compare(baseline, current, SpanIdentityParts.NamePath | SpanIdentityParts.Source);
```

### Overhead guard

The session measures the time spent inside SpanBlame's own callbacks (`SelfOverhead`) when the guard is enabled. If that time exceeds `MaxOverheadPercent` of the session's wall-clock time, capture stops (`OverheadBudgetExceeded` becomes `true`), the EventPipe session is shut down, and the listener stops sampling. The ratio is evaluated only after the session has run 250 ms so startup bursts cannot trip it. With the default (`null`) the guard and its measurement cost nothing. `SelfOverhead` covers SpanBlame's callbacks, not the runtime-side cost of EventPipe sampling, which is controlled by `CaptureAllocations` and `CaptureCpuSamples`.

## API

| Type | Purpose |
|---|---|
| `SpanBlameSession` | Starts/stops capture, owns the ledger and EventPipe collector, returns snapshots |
| `SpanBlameOptions` | Capture toggles, EventPipe buffer size, overhead budget |
| `SpanRecord` | One captured span: identity, timing, attributed allocations and CPU |
| `SpanBlameSnapshot` | Point-in-time run: filters, subtrees, rollups, top consumers, JSON/stream/file serialization |
| `SpanRollup` | Aggregated totals for one span name |
| `SpanBlameDiff` | Run-to-run comparison by span identity, plus JSON/stream/file serialization |
| `SpanDiffEntry` | Per-identity baseline/current cost and deltas |
| `SpanCost` | Count, duration, CPU time, allocated bytes for one side of a diff |
| `SpanIdentityParts` | Flags selecting identity key fields: `NamePath`, `TraceId`, `Source` |
| `SpanCostMetric` | Ranking metric for top consumers: `Duration`, `CpuTime`, `AllocatedBytes` |

## Examples and tests

```
dotnet run -c Release -f net11.0 --project examples/SpanBlame.Examples
dotnet test -c Release --project tests/SpanBlame.Tests
dotnet test -c Release --project tests/SpanBlame.Viewer.Tests
```

The example captures two runs of a small async workload, queries the snapshot, serializes it, and diffs the runs.

## SpanBlame.Viewer

`SpanBlame.Viewer` is a local, offline, read-only cross-platform desktop companion (Avalonia; Windows, Linux, macOS) for inspecting saved snapshots and comparing runs. It reads SpanBlame JSON files directly from disk; it never attaches to processes or opens network sockets.

- **Start**: drag-and-drop or file pickers (one file to explore, two to compare), recent snapshots with missing-file detection, and shortcut hints.
- **Run Explorer**: virtualized timeline (zoom, drag to pan, Shift+drag time range, wheel zoom), search/kind filters, subtree scope, Rollups and Top Consumers tables, span inspector with copy-to-clipboard and parent jump, and warnings for open spans and missing-parent/cycle hierarchies.
- **Compare**: baseline/current pickers, swap, identity key selector (`NamePath`, `NamePath | Source`, `Source`, `TraceId`, `TraceId | NamePath`), sortable diff table with regression/improvement deltas, side-by-side diff inspector, and "Filter Explorer to spans" navigation.
- **Settings**: theme (System/Light/Dark), compact/comfortable row height, decimal/binary byte units, auto/always-milliseconds durations, and recent history size, stored in the platform app-data folder under `SpanBlame.Viewer/prefs.json` (for example `%AppData%\SpanBlame.Viewer\prefs.json` on Windows).
- **Shortcuts**: Ctrl+O, Ctrl+Shift+O, Ctrl+F, Ctrl+I, Ctrl+W, Ctrl+Tab, Ctrl+1..9, Ctrl+,; Esc clears the active filter, +/−/0 zoom and fit the timeline, ↑/↓ select diff entries.

The app targets `net11.0` and uses Avalonia, so it builds and runs on Windows, Linux, and macOS as part of `SpanBlame.slnx`:

```
dotnet run -c Release --project src/SpanBlame.Viewer
```

`SpanBlame.Viewer.Core` holds the testable formatting, settings, snapshot analysis, timeline viewport, diff presentation, and loader logic. `SpanBlame.Viewer.ViewModels` holds the UI-agnostic MVVM view models and commands (CommunityToolkit.Mvvm), so swapping the desktop UI framework only requires new views bound to the same view models; `SpanBlame.Viewer` contains the Avalonia views.

Sample snapshots for trying the viewer live in `samples/snapshots/`: `orders-baseline.json` and `orders-regressed.json` (a comparable pair), `edge-cases.json` (open span, missing parent, parent cycle), and `empty.json`.

## How it works

Attribution relies on an `AsyncLocal<T>` value-changed callback (which fires on execution-context switches, unlike `Activity.CurrentChanged`), per-thread span timelines, and EventPipe events carrying OS thread id and QPC timestamps. Verified runtime behavior and known limits are documented in [docs/attribution-design.md](docs/attribution-design.md).

## License

See [LICENSE](LICENSE).
