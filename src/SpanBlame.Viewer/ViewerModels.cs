using System.Diagnostics;
using Avalonia.Controls;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

public enum TabKind
{
    Start,
    Run,
    Compare,
    Settings,
}

/// <summary>One document tab in the shell. <see cref="Content"/> caches the built view so switching tabs keeps state.</summary>
public sealed class TabEntry
{
    public required TabKind Kind { get; init; }

    public string Title { get; set; } = string.Empty;

    public bool Closeable { get; init; }

    public string? IconGlyph { get; init; }

    public object? State { get; init; }

    public Control? Content { get; set; }
}

public sealed class RunTabState
{
    public required string Path { get; init; }

    public required string FileName { get; init; }

    public bool Loading { get; set; }

    public long FileSizeBytes { get; set; }

    public string? ErrorMessage { get; set; }

    public RunDocument? Document { get; set; }

    public RunExplorerState? Explorer { get; set; }

    public CancellationTokenSource? LoadCts { get; set; }
}

/// <summary>A loaded snapshot with its derived analysis.</summary>
public sealed class RunDocument
{
    public RunDocument(string path, SpanBlameSnapshot snapshot)
    {
        Path = System.IO.Path.GetFullPath(path);
        FileName = System.IO.Path.GetFileName(Path);
        Snapshot = snapshot;
        Analysis = RunAnalysis.Create(snapshot);
    }

    public string Path { get; }

    public string FileName { get; }

    public SpanBlameSnapshot Snapshot { get; }

    public RunAnalysis Analysis { get; }
}

/// <summary>Per-tab Run Explorer state: filter, selection, viewport, and which bottom table is showing.</summary>
public sealed class RunExplorerState
{
    public RunExplorerState(RunAnalysis analysis)
    {
        Viewport = new TimelineViewport(analysis.Summary.TotalDuration);
        View = analysis.Apply(SpanFilter.Empty);
    }

    public string Query { get; set; } = string.Empty;

    public ActivityKind? Kind { get; set; }

    public long? SubtreeRootId { get; set; }

    public TimeRange? Range { get; set; }

    public bool OpenOnly { get; set; }

    public bool AffectedOnly { get; set; }

    public long? SelectedSpanId { get; set; }

    public TimelineViewport Viewport { get; }

    /// <summary>0 = Rollups, 1 = Top consumers.</summary>
    public int BottomTab { get; set; }

    public SpanCostMetric Metric { get; set; } = SpanCostMetric.Duration;

    public bool InspectorVisible { get; set; } = true;

    public FilteredView View { get; set; }

    public SpanFilter ToFilter() => new(Query, Kind, SubtreeRootId, Range, OpenOnly, AffectedOnly);

    public void Recompute(RunAnalysis analysis) => View = analysis.Apply(ToFilter());

    public void ClearFilters()
    {
        Query = string.Empty;
        Kind = null;
        SubtreeRootId = null;
        Range = null;
        OpenOnly = false;
        AffectedOnly = false;
    }
}

public sealed class CompareState
{
    public RunDocument? Baseline { get; set; }

    public RunDocument? Current { get; set; }

    public IdentityOption Identity { get; set; } = IdentityOptions.Default;

    public IReadOnlyList<DiffRow> Rows { get; set; } = [];

    public DiffSortColumn SortColumn { get; set; } = DiffSortColumn.DurationDelta;

    public bool SortDescending { get; set; } = true;

    public string? SelectedIdentity { get; set; }

    public bool Computing { get; set; }

    public bool InspectorVisible { get; set; } = true;

    public int Version { get; set; }
}

/// <summary>Application-level state shared by the shell and its views.</summary>
public sealed class ViewerState
{
    public ViewerPreferencesStore Store { get; private set; } = new();

    public ViewerPreferences Preferences { get; private set; } = new();

    public void LoadPreferences(string? path = null)
    {
        Store = new ViewerPreferencesStore(path);
        Preferences = Store.Load();
    }

    public void SavePreferences() => Store.Save(Preferences);
}
