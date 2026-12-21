using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>Compare: baseline and current slots, identity key, sorted diff table, and diff inspector.</summary>
public sealed partial class CompareViewModel : TabViewModel, IShortcutTarget
{
    private static readonly string[] _identityLabels = [.. IdentityOptions.All.Select(static o => o.Label)];

    private static readonly string[] _inspectorProperties =
    [
        nameof(HasSelectedRow),
        nameof(HasNoSelectedRow),
        nameof(InspectorIdentity),
        nameof(InspectorSubtitle),
        nameof(BadgeText),
        nameof(InspectorBadgeKind),
        nameof(CountMetric),
        nameof(DurationMetric),
        nameof(CpuMetric),
        nameof(AllocatedMetric),
        nameof(HasCurrentDocument),
        nameof(HasBaselineDocument),
    ];

    private static readonly string[] _headerProperties =
    [
        nameof(IdentityHeaderText),
        nameof(CountHeaderText),
        nameof(DurationHeaderText),
        nameof(CpuHeaderText),
        nameof(AllocatedHeaderText),
        nameof(IsIdentitySortActive),
        nameof(IsCountSortActive),
        nameof(IsDurationSortActive),
        nameof(IsCpuSortActive),
        nameof(IsAllocatedSortActive),
    ];

    private readonly ViewerShellViewModel _shell;
    private List<RunDocument> _documents = [];
    private List<string> _documentLabels = [];
    private IReadOnlyList<DiffRow> _rows = [];
    private DiffRowViewModel? _selectedRow;
    private bool _suppressPickers;
    private int _version;

    public CompareViewModel(ViewerShellViewModel shell)
        : base(TabKind.Compare, "Compare", TabIcon.Compare, closeable: false)
    {
        _shell = shell;
    }

    /// <summary>Raised after keyboard navigation moves the selected row.</summary>
    public event Action? SelectionMoved;

    public static IReadOnlyList<string> IdentityLabels => _identityLabels;

    public RunDocument? Baseline { get; private set; }

    public RunDocument? Current { get; private set; }

    public IdentityOption Identity { get; private set; } = IdentityOptions.Default;

    public string? SelectedIdentity { get; private set; }

    public IReadOnlyList<RunDocument> Documents => _documents;

    public IReadOnlyList<string> DocumentLabels => _documentLabels;

    public ObservableCollection<DiffRowViewModel> RowItems { get; } = [];

    public DiffRowViewModel? SelectedRow
    {
        get => _selectedRow;
        private set
        {
            if (ReferenceEquals(_selectedRow, value))
            {
                return;
            }

            _selectedRow = value;
            OnPropertyChanged();
            RaiseInspector();
        }
    }

    /// <summary>The latest recompute task; awaiting it is useful in tests and for callers that need completion.</summary>
    public Task PendingRecompute { get; private set; } = Task.CompletedTask;

    public bool HasBothDocuments => Baseline is not null && Current is not null;

    public bool IsEmptySlotsVisible => !HasBothDocuments;

    public bool IsMessageVisible => HasBothDocuments && _rows.Count == 0;

    public bool IsTableVisible => HasBothDocuments && _rows.Count > 0;

    public string MessageText => Computing ? "Computing diff…" : "No spans in either snapshot.";

    public bool HasCurrentDocument => Current is not null;

    public bool HasBaselineDocument => Baseline is not null;

    public bool HasSelectedRow => _selectedRow is not null;

    public bool HasNoSelectedRow => !HasSelectedRow;

    public string InspectorIdentity => _selectedRow?.Identity ?? string.Empty;

    public string InspectorSubtitle => _selectedRow is null
        ? string.Empty
        : _selectedRow.Row.Status switch
        {
            DiffRowStatus.CurrentOnly => "Only in the current snapshot",
            DiffRowStatus.BaselineOnly => "Only in the baseline snapshot",
            _ => $"Matched by {Identity.Label} across both snapshots",
        };

    public string BadgeText => _selectedRow is null
        ? string.Empty
        : $"{ValueFormatter.FormatPercentDelta(_selectedRow.Row.Entry.Baseline.Duration.Ticks, _selectedRow.Row.Entry.Current.Duration.Ticks)} duration";

    public DeltaDirection InspectorBadgeKind => _selectedRow is null
        ? DeltaDirection.Neutral
        : DiffMetricRowViewModel.DirectionOf(_selectedRow.Row.Entry.DurationDelta.Ticks);

    public DiffMetricRowViewModel CountMetric => BuildMetric("Count",
        entry => ValueFormatter.FormatCount(entry.Baseline.Count),
        entry => ValueFormatter.FormatCount(entry.Current.Count),
        entry => ValueFormatter.FormatDeltaCount(entry.CountDelta),
        entry => entry.CountDelta);

    public DiffMetricRowViewModel DurationMetric => BuildMetric("Duration",
        entry => ValueFormatter.FormatDuration(entry.Baseline.Duration, _shell.Settings.Duration),
        entry => ValueFormatter.FormatDuration(entry.Current.Duration, _shell.Settings.Duration),
        entry => ValueFormatter.FormatDeltaDuration(entry.DurationDelta, _shell.Settings.Duration),
        entry => entry.DurationDelta.Ticks);

    public DiffMetricRowViewModel CpuMetric => BuildMetric("CPU time",
        entry => ValueFormatter.FormatDuration(entry.Baseline.CpuTime, _shell.Settings.Duration),
        entry => ValueFormatter.FormatDuration(entry.Current.CpuTime, _shell.Settings.Duration),
        entry => ValueFormatter.FormatDeltaDuration(entry.CpuTimeDelta, _shell.Settings.Duration),
        entry => entry.CpuTimeDelta.Ticks);

    public DiffMetricRowViewModel AllocatedMetric => BuildMetric("Allocated",
        entry => ValueFormatter.FormatBytes(entry.Baseline.AllocatedBytes, _shell.Settings.Bytes),
        entry => ValueFormatter.FormatBytes(entry.Current.AllocatedBytes, _shell.Settings.Bytes),
        entry => ValueFormatter.FormatDeltaBytes(entry.AllocatedBytesDelta, _shell.Settings.Bytes),
        entry => entry.AllocatedBytesDelta);

    public string IdentityHeaderText => Header($"Identity ({Identity.Label})", DiffSortColumn.Identity);

    public string CountHeaderText => Header("Count Δ", DiffSortColumn.CountDelta);

    public string DurationHeaderText => Header("Duration Δ", DiffSortColumn.DurationDelta);

    public string CpuHeaderText => Header("CPU Δ", DiffSortColumn.CpuTimeDelta);

    public string AllocatedHeaderText => Header("Allocated Δ", DiffSortColumn.AllocatedBytesDelta);

    public bool IsIdentitySortActive => SortColumn == DiffSortColumn.Identity;

    public bool IsCountSortActive => SortColumn == DiffSortColumn.CountDelta;

    public bool IsDurationSortActive => SortColumn == DiffSortColumn.DurationDelta;

    public bool IsCpuSortActive => SortColumn == DiffSortColumn.CpuTimeDelta;

    public bool IsAllocatedSortActive => SortColumn == DiffSortColumn.AllocatedBytesDelta;

    public string ExampleText => $"Example: {Identity.Example}";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MessageText))]
    private bool _computing;

    [ObservableProperty]
    private bool _inspectorVisible = true;

    [ObservableProperty]
    private DiffSortColumn _sortColumn = DiffSortColumn.DurationDelta;

    [ObservableProperty]
    private bool _sortDescending = true;

    [ObservableProperty]
    private int _baselineIndex = -1;

    [ObservableProperty]
    private int _currentIndex = -1;

    [ObservableProperty]
    private int _identityIndex;

    public override void ApplySettings(ViewerSettings settings)
    {
        RefreshDocuments();
        if (_rows.Count > 0)
        {
            RebuildRowItems();
        }

        RaiseTableState();
        RaiseHeaders();
        RaiseInspector();
    }

    public void RefreshDocuments()
    {
        var documents = new List<RunDocument>(_shell.GetOpenDocuments());
        if (Baseline is not null && !documents.Contains(Baseline))
        {
            documents.Add(Baseline);
        }

        if (Current is not null && !documents.Contains(Current))
        {
            documents.Add(Current);
        }

        _documents = documents;
        _documentLabels = [.. documents.Select(DocLabel)];
        OnPropertyChanged(nameof(Documents));
        OnPropertyChanged(nameof(DocumentLabels));
        SyncIndices();
    }

    public void SetComparison(RunDocument? baseline, RunDocument? current)
    {
        Baseline = baseline;
        Current = current;
        RefreshDocuments();
        RaiseTableState();
        OnComparisonInputChanged();
    }

    public async Task RecomputeAsync()
    {
        var baseline = Baseline;
        var current = Current;
        var version = ++_version;
        if (baseline is null || current is null)
        {
            Computing = false;
            _rows = [];
            SelectedIdentity = null;
            ClearRows();
            RaiseTableState();
            RaiseInspector();
            return;
        }

        Computing = true;
        var parts = Identity.Parts;
        var rows = await Task.Run(() => DiffRows.Build(SpanBlameDiff.Compare(baseline.Snapshot, current.Snapshot, parts)));
        if (version != _version)
        {
            return;
        }

        _rows = DiffRows.Sort(rows, SortColumn, SortDescending);
        Computing = false;
        RebuildRowItems();
    }

    public void MoveSelection(int delta)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        var index = -1;
        if (SelectedIdentity is not null)
        {
            for (var i = 0; i < _rows.Count; i++)
            {
                if (_rows[i].Identity == SelectedIdentity)
                {
                    index = i;
                    break;
                }
            }
        }

        index = index < 0
            ? (delta >= 0 ? 0 : _rows.Count - 1)
            : Math.Clamp(index + delta, 0, _rows.Count - 1);
        var target = _rows[index].Identity;
        var vm = RowItems.FirstOrDefault(v => v.Identity == target);
        if (vm is not null)
        {
            SelectRow(vm);
            SelectionMoved?.Invoke();
        }
    }

    public bool HandleShortcut(ShortcutKind kind)
    {
        switch (kind)
        {
            case ShortcutKind.SelectPrevious:
                MoveSelection(-1);
                return true;
            case ShortcutKind.SelectNext:
                MoveSelection(1);
                return true;
            case ShortcutKind.ToggleInspector:
                ToggleInspector();
                return true;
            default:
                return false;
        }
    }

    [RelayCommand]
    private void Swap()
    {
        (Baseline, Current) = (Current, Baseline);
        SyncIndices();
        RaiseTableState();
        OnComparisonInputChanged();
    }

    [RelayCommand]
    private Task ChooseBaselineAsync() => _shell.ChooseCompareSlotAsync(baselineSlot: true);

    [RelayCommand]
    private Task ChooseCurrentAsync() => _shell.ChooseCompareSlotAsync(baselineSlot: false);

    [RelayCommand]
    private void Sort(DiffSortColumn column)
    {
        if (_rows.Count == 0)
        {
            return;
        }

        if (SortColumn == column)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = column != DiffSortColumn.Identity;
        }

        _rows = DiffRows.Sort(_rows, SortColumn, SortDescending);
        RebuildRowItems();
    }

    [RelayCommand]
    private void ToggleInspector() => InspectorVisible = !InspectorVisible;

    [RelayCommand]
    private void FilterCurrent()
    {
        if (Current is not null && _selectedRow is not null)
        {
            JumpTo(Current, _selectedRow.Row.Entry);
        }
    }

    [RelayCommand]
    private void FilterBaseline()
    {
        if (Baseline is not null && _selectedRow is not null)
        {
            JumpTo(Baseline, _selectedRow.Row.Entry);
        }
    }

    partial void OnComputingChanged(bool value) => RaiseTableState();

    partial void OnSortColumnChanged(DiffSortColumn value) => RaiseHeaders();

    partial void OnSortDescendingChanged(bool value) => RaiseHeaders();

    partial void OnBaselineIndexChanged(int value)
    {
        if (_suppressPickers)
        {
            return;
        }

        if (value < 0)
        {
            if (Baseline is not null)
            {
                SyncIndices();
            }

            return;
        }

        var doc = IndexDoc(value);
        if (ReferenceEquals(doc, Baseline))
        {
            return;
        }

        Baseline = doc;
        RaiseTableState();
        OnComparisonInputChanged();
    }

    partial void OnCurrentIndexChanged(int value)
    {
        if (_suppressPickers)
        {
            return;
        }

        if (value < 0)
        {
            if (Current is not null)
            {
                SyncIndices();
            }

            return;
        }

        var doc = IndexDoc(value);
        if (ReferenceEquals(doc, Current))
        {
            return;
        }

        Current = doc;
        RaiseTableState();
        OnComparisonInputChanged();
    }

    partial void OnIdentityIndexChanged(int value)
    {
        if (_suppressPickers)
        {
            return;
        }

        if (value < 0 || value >= IdentityOptions.All.Count)
        {
            if (value < 0)
            {
                SyncIndices();
            }

            return;
        }

        Identity = IdentityOptions.All[value];
        OnPropertyChanged(nameof(Identity));
        OnPropertyChanged(nameof(ExampleText));
        SortColumn = DiffSortColumn.DurationDelta;
        SortDescending = true;
        RaiseHeaders();
        OnComparisonInputChanged();
    }

    private static DeltaDirection DirectionOf(long value)
        => value > 0 ? DeltaDirection.Regression : value < 0 ? DeltaDirection.Improvement : DeltaDirection.Neutral;

    private void OnComparisonInputChanged()
    {
        _rows = [];
        SelectedIdentity = null;
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = false;
            _selectedRow = null;
            OnPropertyChanged(nameof(SelectedRow));
        }

        RowItems.Clear();
        RaiseTableState();
        RaiseInspector();
        PendingRecompute = RecomputeAsync();
    }

    private void ClearRows()
    {
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = false;
            _selectedRow = null;
            OnPropertyChanged(nameof(SelectedRow));
        }

        RowItems.Clear();
    }

    private void RebuildRowItems()
    {
        var selectedIdentity = SelectedIdentity;
        RowItems.Clear();
        foreach (var row in _rows)
        {
            RowItems.Add(new DiffRowViewModel(row, _shell.Settings, SelectRow));
        }

        var selected = selectedIdentity is null
            ? null
            : RowItems.FirstOrDefault(v => v.Identity == selectedIdentity);
        selected ??= RowItems.FirstOrDefault();
        if (selected is not null)
        {
            SelectedIdentity = selected.Identity;
            _selectedRow = selected;
            selected.IsSelected = true;
            OnPropertyChanged(nameof(SelectedRow));
        }
        else
        {
            SelectedIdentity = null;
            _selectedRow = null;
            OnPropertyChanged(nameof(SelectedRow));
        }

        RaiseTableState();
        RaiseInspector();
    }

    private void SelectRow(DiffRowViewModel? row)
    {
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = false;
        }

        _selectedRow = row;
        if (row is not null)
        {
            row.IsSelected = true;
            SelectedIdentity = row.Identity;
        }
        else
        {
            SelectedIdentity = null;
        }

        OnPropertyChanged(nameof(SelectedRow));
        RaiseInspector();
    }

    private DiffMetricRowViewModel BuildMetric(
        string label,
        Func<SpanDiffEntry, string> baselineText,
        Func<SpanDiffEntry, string> currentText,
        Func<SpanDiffEntry, string> deltaText,
        Func<SpanDiffEntry, long> deltaValue)
    {
        if (_selectedRow is not { } row)
        {
            return DiffMetricRowViewModel.Empty;
        }

        var entry = row.Row.Entry;
        return new DiffMetricRowViewModel(label, baselineText(entry), currentText(entry), deltaText(entry), deltaValue(entry));
    }

    private string Header(string text, DiffSortColumn column)
        => text + (SortColumn == column ? (SortDescending ? " ↓" : " ↑") : string.Empty);

    private string DocLabel(RunDocument doc)
        => $"{doc.FileName} · {ValueFormatter.FormatDuration(doc.Analysis.Summary.TotalDuration, _shell.Settings.Duration)}";

    private RunDocument? IndexDoc(int index)
        => index >= 0 && index < _documents.Count ? _documents[index] : null;

    private void SyncIndices()
    {
        _suppressPickers = true;
        BaselineIndex = IndexOfDoc(Baseline);
        CurrentIndex = IndexOfDoc(Current);
        IdentityIndex = IdentityIndexFor(Identity);
        _suppressPickers = false;
    }

    private int IndexOfDoc(RunDocument? doc)
    {
        for (var i = 0; i < _documents.Count; i++)
        {
            if (ReferenceEquals(_documents[i], doc))
            {
                return i;
            }
        }

        return -1;
    }

    private static int IdentityIndexFor(IdentityOption option)
    {
        for (var i = 0; i < IdentityOptions.All.Count; i++)
        {
            if (IdentityOptions.All[i] == option)
            {
                return i;
            }
        }

        return 0;
    }

    private void JumpTo(RunDocument document, SpanDiffEntry entry)
    {
        var query = DiffRows.FilterQueryFor(entry.Identity, Identity.Parts);
        _shell.JumpToExplorer(document, query);
    }

    private void RaiseTableState()
    {
        OnPropertyChanged(nameof(HasBothDocuments));
        OnPropertyChanged(nameof(IsEmptySlotsVisible));
        OnPropertyChanged(nameof(IsMessageVisible));
        OnPropertyChanged(nameof(IsTableVisible));
        OnPropertyChanged(nameof(MessageText));
        OnPropertyChanged(nameof(HasCurrentDocument));
        OnPropertyChanged(nameof(HasBaselineDocument));
    }

    private void RaiseHeaders()
    {
        foreach (var name in _headerProperties)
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

/// <summary>One row in the diff table.</summary>
public sealed partial class DiffRowViewModel : ObservableObject
{
    public DiffRowViewModel(DiffRow row, ViewerSettings settings, Action<DiffRowViewModel> onSelect)
    {
        Row = row;
        Identity = row.Identity;
        var entry = row.Entry;
        CountText = ValueFormatter.FormatDeltaCount(entry.CountDelta);
        CountDirection = DirectionOf(entry.CountDelta);
        DurationText = ValueFormatter.FormatDeltaDuration(entry.DurationDelta, settings.Duration);
        DurationDirection = DirectionOf(entry.DurationDelta.Ticks);
        CpuText = ValueFormatter.FormatDeltaDuration(entry.CpuTimeDelta, settings.Duration);
        CpuDirection = DirectionOf(entry.CpuTimeDelta.Ticks);
        AllocatedText = ValueFormatter.FormatDeltaBytes(entry.AllocatedBytesDelta, settings.Bytes);
        AllocatedDirection = DirectionOf(entry.AllocatedBytesDelta);
        RowHeight = settings.RowHeight;
        SelectCommand = new RelayCommand(() => onSelect(this));
    }

    public DiffRow Row { get; }

    public string Identity { get; }

    public DiffRowStatus Status => Row.Status;

    public bool HasBadge => Row.Status != DiffRowStatus.Matched;

    public string BadgeText => DiffRows.StatusLabel(Row.Status);

    public string CountText { get; }

    public DeltaDirection CountDirection { get; }

    public string DurationText { get; }

    public DeltaDirection DurationDirection { get; }

    public string CpuText { get; }

    public DeltaDirection CpuDirection { get; }

    public string AllocatedText { get; }

    public DeltaDirection AllocatedDirection { get; }

    public double RowHeight { get; }

    public IRelayCommand SelectCommand { get; }

    [ObservableProperty]
    private bool _isSelected;

    private static DeltaDirection DirectionOf(long value)
        => value > 0 ? DeltaDirection.Regression : value < 0 ? DeltaDirection.Improvement : DeltaDirection.Neutral;
}

/// <summary>Semantic direction of a metric delta; the view maps it to theme colors.</summary>
public enum DeltaDirection
{
    Neutral,
    Regression,
    Improvement,
}

/// <summary>One metric row in the diff inspector.</summary>
public sealed record DiffMetricRowViewModel(
    string Label,
    string BaselineText,
    string CurrentText,
    string DeltaText,
    long DeltaValue)
{
    public static DiffMetricRowViewModel Empty { get; } = new(string.Empty, string.Empty, string.Empty, string.Empty, 0);

    public DeltaDirection Direction => DirectionOf(DeltaValue);

    public static DeltaDirection DirectionOf(long value)
        => value > 0 ? DeltaDirection.Regression : value < 0 ? DeltaDirection.Improvement : DeltaDirection.Neutral;
}
