using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>Run Explorer: timeline state, filters, rollups / top consumers, and the span inspector.</summary>
public sealed partial class RunExplorerViewModel : ObservableObject, IShortcutTarget
{
    private const int _topConsumerLimit = 100;

    private static readonly ActivityKind?[] _kindValues =
    [
        null,
        ActivityKind.Server,
        ActivityKind.Client,
        ActivityKind.Internal,
        ActivityKind.Producer,
        ActivityKind.Consumer,
    ];

    private static readonly string[] _kindLabels =
    [
        "Kind: All",
        "Server",
        "Client",
        "Internal",
        "Producer",
        "Consumer",
    ];

    private static readonly string[] _inspectorProperties =
    [
        nameof(HasSelectedSpan),
        nameof(HasNoSelectedSpan),
        nameof(InspectorSpanName),
        nameof(InspectorSubtitle),
        nameof(InspectorRelativeStartText),
        nameof(InspectorIsOpen),
        nameof(InspectorDurationText),
        nameof(InspectorCpuText),
        nameof(InspectorAllocatedText),
        nameof(HasParent),
        nameof(HasNoParent),
        nameof(ParentLabel),
        nameof(InspectorChildrenText),
        nameof(HasTraceId),
        nameof(TraceIdLine),
        nameof(HasSpanId),
        nameof(SpanIdLine),
        nameof(DurationTicksLine),
        nameof(AllocatedBytesLine),
        nameof(CpuTicksLine),
        nameof(SubtreeActive),
        nameof(SubtreeButtonText),
    ];

    private static readonly string[] _summaryProperties =
    [
        nameof(SpanCountText),
        nameof(TotalDurationText),
        nameof(CpuTimeText),
        nameof(AllocatedText),
        nameof(ClockText),
        nameof(OpenSpansText),
        nameof(HierarchyWarningText),
        nameof(EmptySnapshotText),
    ];

    private readonly ViewerShellViewModel _shell;
    private readonly RunTabViewModel _runTab;
    private readonly IClipboardService _clipboard;
    private bool _suppressFilter;

    public RunExplorerViewModel(
        ViewerShellViewModel shell,
        RunTabViewModel runTab,
        RunDocument document,
        IClipboardService clipboard)
    {
        _shell = shell;
        _runTab = runTab;
        _clipboard = clipboard;
        Document = document;
        Analysis = document.Analysis;
        Settings = shell.Settings;
        Viewport = new TimelineViewport(Analysis.Summary.TotalDuration);
        View = Analysis.Apply(SpanFilter.Empty);
        RebuildBottom();
    }

    public event Action? VisualInvalidated;

    public event Action<long>? RevealSpanRequested;

    public event Action? FocusSearchRequested;

    public static IReadOnlyList<string> KindLabels => _kindLabels;

    public RunDocument Document { get; }

    public RunAnalysis Analysis { get; }

    public ViewerSettings Settings { get; private set; }

    public TimelineViewport Viewport { get; }

    public FilteredView View { get; private set; }

    public ObservableCollection<RollupRowViewModel> RollupRows { get; } = [];

    public ObservableCollection<TopConsumerRowViewModel> TopRows { get; } = [];

    public long? SelectedSpanId { get; private set; }

    public long? SubtreeRootId { get; private set; }

    public bool IsEmptySnapshot => Analysis.Summary.IsEmpty;

    public bool HasSpans => !IsEmptySnapshot;

    public bool HasOpenSpans => Analysis.Summary.OpenSpanCount > 0;

    public bool HasHierarchyWarning => Analysis.Summary.HierarchyWarningCount > 0;

    public bool HasWindow => Range is not null;

    public bool HasActiveFilters => ToFilter().ActiveCount > 0;

    public bool IsRollupsTab => BottomTab == 0;

    public bool IsTopTab => BottomTab == 1;

    public bool IsDurationMetric => Metric == SpanCostMetric.Duration;

    public bool IsCpuMetric => Metric == SpanCostMetric.CpuTime;

    public bool IsAllocatedMetric => Metric == SpanCostMetric.AllocatedBytes;

    public string SpanCountText => ValueFormatter.FormatCount(Analysis.Summary.SpanCount);

    public string TotalDurationText => ValueFormatter.FormatDuration(Analysis.Summary.TotalDuration, Settings.Duration);

    public string CpuTimeText => ValueFormatter.FormatDuration(Analysis.Summary.TotalCpuTime, Settings.Duration);

    public string AllocatedText => ValueFormatter.FormatBytes(Analysis.Summary.TotalAllocatedBytes, Settings.Bytes);

    public string ClockText => ValueFormatter.FormatFrequency(Analysis.Summary.StopwatchFrequency);

    public string OpenSpansText
        => $"{ValueFormatter.Plural(Analysis.Summary.OpenSpanCount, "open span", "open spans")} (endTimestamp = 0)";

    public string HierarchyWarningText
    {
        get
        {
            var n = Analysis.Summary.HierarchyWarningCount;
            return $"Hierarchy warning: {n} {(n == 1 ? "span references" : "spans reference")} a missing parent or form a cycle; shown at root level.";
        }
    }

    public string EmptySnapshotText
        => $"{Document.FileName} is valid (version 1, {ClockText}) but recorded 0 spans.";

    public string WindowText => Range is { } range
        ? $"Window: {ValueFormatter.FormatRelative(range.Start, Settings.Duration)} – {ValueFormatter.FormatRelative(range.End, Settings.Duration)}"
        : string.Empty;

    public string FilterInfoText
    {
        get
        {
            var active = ToFilter().ActiveCount;
            return active > 0 ? $"{active} filter{(active == 1 ? string.Empty : "s")}" : string.Empty;
        }
    }

    public string RollupMetaText => $"{View.Rollups.Count} distinct names · sorted by Duration";

    public string TopDurationHeader => Metric == SpanCostMetric.Duration ? "Duration ↓" : "Duration";

    public string TopCpuHeader => Metric == SpanCostMetric.CpuTime ? "CPU time ↓" : "CPU time";

    public string TopAllocatedHeader => Metric == SpanCostMetric.AllocatedBytes ? "Allocated ↓" : "Allocated";

    [ObservableProperty]
    private string _query = string.Empty;

    [ObservableProperty]
    private int _kindIndex;

    [ObservableProperty]
    private bool _openOnly;

    [ObservableProperty]
    private bool _affectedOnly;

    [ObservableProperty]
    private TimeRange? _range;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsRollupsTab))]
    [NotifyPropertyChangedFor(nameof(IsTopTab))]
    private int _bottomTab;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDurationMetric))]
    [NotifyPropertyChangedFor(nameof(IsCpuMetric))]
    [NotifyPropertyChangedFor(nameof(IsAllocatedMetric))]
    [NotifyPropertyChangedFor(nameof(TopDurationHeader))]
    [NotifyPropertyChangedFor(nameof(TopCpuHeader))]
    [NotifyPropertyChangedFor(nameof(TopAllocatedHeader))]
    private SpanCostMetric _metric = SpanCostMetric.Duration;

    [ObservableProperty]
    private bool _inspectorVisible = true;

    private SpanRecord? SelectedSpan
    {
        get
        {
            if (SelectedSpanId is not { } id)
            {
                return null;
            }

            return View.Spans.FirstOrDefault(s => s.Id == id)
                ?? Document.Snapshot.Spans.FirstOrDefault(s => s.Id == id);
        }
    }

    private SpanRecord? ParentSpan
    {
        get
        {
            var span = SelectedSpan;
            return span is { ParentId: not 0 } ? Document.Snapshot.Spans.FirstOrDefault(s => s.Id == span.ParentId) : null;
        }
    }

    private string TraceIdHex => SelectedSpan is { TraceId: { } traceId } && traceId != default ? traceId.ToHexString() : string.Empty;

    private string SpanIdHex => SelectedSpan is { SpanId: { } spanId } && spanId != default ? spanId.ToHexString() : string.Empty;

    public bool HasSelectedSpan => SelectedSpan is not null;

    public bool HasNoSelectedSpan => !HasSelectedSpan;

    public string InspectorSpanName => SelectedSpan?.Name ?? string.Empty;

    public string InspectorSubtitle
        => SelectedSpan is { } span ? $"{span.Source} · {span.Kind} · ledger #{span.Id}" : string.Empty;

    public string InspectorRelativeStartText
        => SelectedSpan is { } span ? ValueFormatter.FormatRelative(Analysis.RelativeStart(span), Settings.Duration) : string.Empty;

    public bool InspectorIsOpen => SelectedSpan is { EndTimestamp: 0 };

    public string InspectorDurationText
        => SelectedSpan is { } span
            ? (span.EndTimestamp == 0 ? "open" : ValueFormatter.FormatDuration(span.Duration, Settings.Duration))
            : string.Empty;

    public string InspectorCpuText
        => SelectedSpan is { } span ? ValueFormatter.FormatDuration(span.CpuTime, Settings.Duration) : string.Empty;

    public string InspectorAllocatedText
        => SelectedSpan is { } span ? ValueFormatter.FormatBytes(span.AllocatedBytes, Settings.Bytes) : string.Empty;

    public bool HasParent => ParentSpan is not null;

    public bool HasNoParent => !HasParent;

    public string ParentLabel => ParentSpan is { } parent ? $"#{parent.Id} {parent.Name}" : string.Empty;

    public string InspectorChildrenText
    {
        get
        {
            var span = SelectedSpan;
            var row = span is null ? null : Analysis.Rows.FirstOrDefault(r => r.Span.Id == span.Id);
            return ValueFormatter.FormatCount(row?.ChildCount ?? 0);
        }
    }

    public bool HasTraceId => TraceIdHex.Length > 0;

    public string TraceIdLine => $"traceId: {(HasTraceId ? TraceIdHex : "—")}";

    public bool HasSpanId => SpanIdHex.Length > 0;

    public string SpanIdLine => $"spanId: {(HasSpanId ? SpanIdHex : "—")}";

    public string DurationTicksLine
        => $"durationTicks: {(SelectedSpan is { } span ? ValueFormatter.FormatTicks(span.Duration.Ticks) : "—")}";

    public string AllocatedBytesLine
        => $"allocatedBytes: {(SelectedSpan is { } span ? ValueFormatter.FormatCount(span.AllocatedBytes) : "—")}";

    public string CpuTicksLine
        => $"cpuTicks: {(SelectedSpan is { } span ? ValueFormatter.FormatCount(span.CpuTicks) : "—")}";

    public bool SubtreeActive => SelectedSpan is { } span && SubtreeRootId == span.Id;

    public string SubtreeButtonText => SubtreeActive ? "Clear subtree" : "Filter to subtree";

    public SpanFilter ToFilter() => new(Query, Kind, SubtreeRootId, Range, OpenOnly, AffectedOnly);

    public ActivityKind? Kind => KindIndex >= 0 && KindIndex < _kindValues.Length ? _kindValues[KindIndex] : null;

    public void ApplySettings(ViewerSettings settings)
    {
        Settings = settings;
        RebuildBottom();
        RaiseSummary();
        RaiseInspector();
        VisualInvalidated?.Invoke();
    }

    public void ApplyJump(string query)
    {
        ClearFilterFields();
        _suppressFilter = true;
        Query = query;
        _suppressFilter = false;
        ApplyFilter();
        var first = View.Spans.Count > 0 ? View.Spans[0].Id : (long?)null;
        SetSelection(first, reveal: false);
    }

    public void SelectFromTimeline(long? spanId) => SetSelection(spanId, reveal: false);

    [RelayCommand]
    public void ZoomIn() => Zoom(1.25);

    [RelayCommand]
    public void ZoomOut() => Zoom(0.8);

    [RelayCommand]
    public void Fit()
    {
        Viewport.Fit();
        VisualInvalidated?.Invoke();
    }

    public void ZoomAt(double factor, double anchorFraction)
    {
        Viewport.ZoomAt(factor, anchorFraction);
        VisualInvalidated?.Invoke();
    }

    public void PanByFraction(double delta)
    {
        Viewport.PanByFraction(delta);
        VisualInvalidated?.Invoke();
    }

    public bool HandleShortcut(ShortcutKind kind)
    {
        switch (kind)
        {
            case ShortcutKind.FocusSearch:
                FocusSearchRequested?.Invoke();
                return true;
            case ShortcutKind.ToggleInspector:
                ToggleInspector();
                return true;
            case ShortcutKind.Clear:
                ClearOneLevel();
                return true;
            case ShortcutKind.ZoomIn:
                ZoomIn();
                return true;
            case ShortcutKind.ZoomOut:
                ZoomOut();
                return true;
            case ShortcutKind.Fit:
                Fit();
                return true;
            default:
                return false;
        }
    }

    [RelayCommand]
    private void SelectSpan(long? spanId) => SetSelection(spanId, reveal: true);

    [RelayCommand]
    private void SelectParent()
    {
        if (ParentSpan is { } parent)
        {
            SetSelection(parent.Id, reveal: true);
        }
    }

    [RelayCommand]
    private void ToggleSubtree()
    {
        if (SelectedSpan is not { } span)
        {
            return;
        }

        SubtreeRootId = SubtreeRootId == span.Id ? null : span.Id;
        ApplyFilter();
    }

    [RelayCommand]
    private Task CopySpanNameAsync()
        => SelectedSpan is { } span ? _clipboard.SetTextAsync(span.Name) : Task.CompletedTask;

    [RelayCommand]
    private Task CopyTraceIdAsync()
        => HasTraceId ? _clipboard.SetTextAsync(TraceIdHex) : Task.CompletedTask;

    [RelayCommand]
    private Task CopySpanIdAsync()
        => HasSpanId ? _clipboard.SetTextAsync(SpanIdHex) : Task.CompletedTask;

    [RelayCommand]
    private void ClearWindow() => Range = null;

    [RelayCommand]
    private void IsolateOpenSpans() => OpenOnly = true;

    [RelayCommand]
    private void ShowAffected() => AffectedOnly = true;

    [RelayCommand]
    private void ResetFilters()
    {
        ClearFilterFields();
        ApplyFilter();
    }

    [RelayCommand]
    private void SelectBottomTab(int index) => BottomTab = index;

    [RelayCommand]
    private void SelectMetric(SpanCostMetric metric) => Metric = metric;

    [RelayCommand]
    private void ToggleInspector() => InspectorVisible = !InspectorVisible;

    [RelayCommand]
    private void CompareWith() => _shell.CompareWithDocument(Document);

    [RelayCommand]
    private void CloseTab() => _shell.CloseTab(_runTab);

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnQueryChanged(string value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnKindIndexChanged(int value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnOpenOnlyChanged(bool value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnAffectedOnlyChanged(bool value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnRangeChanged(TimeRange? value)
    {
        if (!_suppressFilter)
        {
            ApplyFilter();
        }
    }

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnBottomTabChanged(int value) => RebuildBottom();

    // ReSharper disable once UnusedParameterInPartialMethod
    partial void OnMetricChanged(SpanCostMetric value) => RebuildBottom();

    private void Zoom(double factor)
    {
        Viewport.ZoomAt(factor, 0.5);
        VisualInvalidated?.Invoke();
    }

    private void ClearFilterFields()
    {
        _suppressFilter = true;
        Query = string.Empty;
        KindIndex = 0;
        OpenOnly = false;
        AffectedOnly = false;
        Range = null;
        SubtreeRootId = null;
        _suppressFilter = false;
    }

    private void ClearOneLevel()
    {
        if (Range is not null)
        {
            Range = null;
            return;
        }

        if (SubtreeRootId is not null)
        {
            SubtreeRootId = null;
            ApplyFilter();
            return;
        }

        if (ToFilter().IsActive)
        {
            ResetFilters();
        }
    }

    private void ApplyFilter()
    {
        View = Analysis.Apply(ToFilter());
        if (SelectedSpanId is { } id && View.Spans.All(s => s.Id != id))
        {
            SelectedSpanId = null;
        }

        RebuildBottom();
        RaiseToolbar();
        RaiseInspector();
        VisualInvalidated?.Invoke();
    }

    private void SetSelection(long? spanId, bool reveal)
    {
        SelectedSpanId = spanId;
        SyncRowSelection();
        if (reveal && spanId is { } id)
        {
            RevealSpanRequested?.Invoke(id);
        }

        RaiseInspector();
        VisualInvalidated?.Invoke();
    }

    private void RebuildBottom()
    {
        RollupRows.Clear();
        TopRows.Clear();
        if (BottomTab == 0)
        {
            foreach (var row in View.Rollups)
            {
                var spanId = View.Spans.FirstOrDefault(s => s.Name == row.Name)?.Id;
                RollupRows.Add(new RollupRowViewModel(row, Settings, () => SetSelection(spanId, reveal: true)));
            }
        }
        else
        {
            foreach (var span in View.GetTopConsumers(Metric, _topConsumerLimit))
            {
                var id = span.Id;
                TopRows.Add(new TopConsumerRowViewModel(span, Settings, () => SetSelection(id, reveal: true)));
            }
        }

        SyncRowSelection();
        OnPropertyChanged(nameof(RollupMetaText));
    }

    private void SyncRowSelection()
    {
        var span = SelectedSpanId is { } id ? View.Spans.FirstOrDefault(s => s.Id == id) : null;
        foreach (var row in RollupRows)
        {
            row.IsSelected = span is not null && row.Name == span.Name;
        }

        foreach (var row in TopRows)
        {
            row.IsSelected = SelectedSpanId is { } selectedId && row.SpanId == selectedId;
        }
    }

    private void RaiseToolbar()
    {
        OnPropertyChanged(nameof(HasWindow));
        OnPropertyChanged(nameof(WindowText));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(FilterInfoText));
    }

    private void RaiseSummary()
    {
        foreach (var name in _summaryProperties)
        {
            OnPropertyChanged(name);
        }
    }

    private void RaiseInspector()
    {
        foreach (var name in _inspectorProperties)
        {
            OnPropertyChanged(name);
        }
    }
}

/// <summary>One row in the Rollups table.</summary>
public sealed partial class RollupRowViewModel(RollupRow row, ViewerSettings settings, Action onSelect) : ObservableObject
{
    public string Name { get; } = row.Name;

    public string CountText { get; } = ValueFormatter.FormatCount(row.Count);

    public string DurationText { get; } = row.HasOpenSpans ? "open" : ValueFormatter.FormatDuration(row.TotalDuration, settings.Duration);

    public bool DurationIsOpen { get; } = row.HasOpenSpans;

    public string CpuText { get; } = ValueFormatter.FormatDuration(row.TotalCpuTime, settings.Duration);

    public string AllocatedText { get; } = ValueFormatter.FormatBytes(row.TotalAllocatedBytes, settings.Bytes);

    public double RowHeight { get; } = settings.RowHeight;

    public IRelayCommand SelectCommand { get; } = new RelayCommand(onSelect);

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>One row in the Top consumers table.</summary>
public sealed partial class TopConsumerRowViewModel : ObservableObject
{
    public TopConsumerRowViewModel(SpanRecord span, ViewerSettings settings, Action onSelect)
    {
        SpanId = span.Id;
        Name = span.Name;
        DurationIsOpen = span.EndTimestamp == 0;
        DurationText = DurationIsOpen ? "open" : ValueFormatter.FormatDuration(span.Duration, settings.Duration);
        CpuText = ValueFormatter.FormatDuration(span.CpuTime, settings.Duration);
        AllocatedText = ValueFormatter.FormatBytes(span.AllocatedBytes, settings.Bytes);
        RowHeight = settings.RowHeight;
        SelectCommand = new RelayCommand(onSelect);
    }

    public long SpanId { get; }

    public string Name { get; }

    public string DurationText { get; }

    public bool DurationIsOpen { get; }

    public string CpuText { get; }

    public string AllocatedText { get; }

    public double RowHeight { get; }

    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isSelected;
}
