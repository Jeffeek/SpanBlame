using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

/// <summary>Compare: baseline and current pickers, identity key selector, sorted diff table, diff inspector.</summary>
public sealed class CompareView : UserControl, IShortcutTarget
{
    private readonly MainPage _host;
    private readonly CompareState _state;
    private readonly Palette _p;
    private readonly ViewerSettings _settings;

    private ComboBox _baselinePicker = null!;
    private ComboBox _currentPicker = null!;
    private ComboBox _identityPicker = null!;
    private TextBlock _exampleLabel = null!;
    private ContentControl _tableHeaderHost = null!;
    private ContentControl _tableEmptyHost = null!;
    private ListBox _table = null!;
    private Grid _tableHost = null!;
    private Grid _inspectorColumn = null!;
    private ContentControl _inspectorHost = null!;
    private List<DiffRowVm> _rowVms = [];
    private DiffRowVm? _selectedRow;
    private List<RunDocument> _pickerDocs = [];
    private bool _suppressPickers;

    public CompareView(MainPage host, CompareState state, Palette palette, ViewerSettings settings)
    {
        _host = host;
        _state = state;
        _p = palette;
        _settings = settings;

        var root = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Px(1), Metrics.Star),
            Background = Ui.Brush(_p.SurfaceContainerLowest),
        };
        root.Put(BuildHeader(), 0, 0);
        root.Put(Ui.Hairline(_p.OutlineVariant), 0, 1);
        root.Put(BuildBody(), 0, 2);
        Content = root;

        RebuildBody();
        if (_state.Rows.Count == 0 && (_state.Baseline is not null || _state.Current is not null))
        {
            _ = RecomputeAsync();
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
                _state.InspectorVisible = !_state.InspectorVisible;
                _inspectorColumn.IsVisible = _state.InspectorVisible;
                return true;
            default:
                return false;
        }
    }

    /// <summary>Recomputes the diff from the current baseline, current snapshot, and identity key.</summary>
    public async Task RecomputeAsync()
    {
        var baseline = _state.Baseline;
        var current = _state.Current;
        var version = ++_state.Version;
        if (baseline is null || current is null)
        {
            _state.Computing = false;
            _state.Rows = [];
            _state.SelectedIdentity = null;
            RebuildBody();
            return;
        }

        _state.Computing = true;
        UpdateBusy();
        var parts = _state.Identity.Parts;
        var rows = await Task.Run(() => DiffRows.Build(SpanBlameDiff.Compare(baseline.Snapshot, current.Snapshot, parts)));
        if (version != _state.Version)
        {
            return;
        }

        _state.Rows = DiffRows.Sort(rows, _state.SortColumn, _state.SortDescending);
        _state.Computing = false;
        _state.SelectedIdentity = _state.Rows.Count > 0 ? _state.Rows[0].Identity : null;
        RebuildBody();
    }

    private Border BuildHeader()
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 12,
        };

        _pickerDocs = [.. _host.GetOpenDocuments()];
        if (_state.Baseline is not null && !_pickerDocs.Contains(_state.Baseline))
        {
            _pickerDocs.Add(_state.Baseline);
        }

        if (_state.Current is not null && !_pickerDocs.Contains(_state.Current))
        {
            _pickerDocs.Add(_state.Current);
        }

        var items = _pickerDocs.Select(DocLabel).ToList();

        var pickers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        _baselinePicker = Ui.Picker(items, _state.Baseline is null ? -1 : _pickerDocs.IndexOf(_state.Baseline), 190, _p, index =>
        {
            if (_suppressPickers)
            {
                return;
            }

            _state.Baseline = IndexDoc(index);
            OnComparisonInputChanged();
        });
        _currentPicker = Ui.Picker(items, _state.Current is null ? -1 : _pickerDocs.IndexOf(_state.Current), 190, _p, index =>
        {
            if (_suppressPickers)
            {
                return;
            }

            _state.Current = IndexDoc(index);
            OnComparisonInputChanged();
        });

        var baselineBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        baselineBox.Children.Add(Ui.Label("Baseline:", Type.LabelSm, _p.OnSurfaceVariant));
        baselineBox.Children.Add(_baselinePicker);
        pickers.Children.Add(Ui.PickerBox(baselineBox, _p.SurfaceContainerLowest, _p.OutlineVariant));

        var swap = Ui.IconButton(Icons.SwapHoriz, "Swap baseline and current", Swap, _p.OnSurface, _p.SurfaceContainerLowest);
        swap.BorderBrush = Ui.Brush(_p.OutlineVariant);
        swap.BorderThickness = new Thickness(1);
        pickers.Children.Add(swap);

        var currentBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        currentBox.Children.Add(Ui.Label("Current:", Type.LabelSm, _p.OnSurfaceVariant));
        currentBox.Children.Add(_currentPicker);
        pickers.Children.Add(Ui.PickerBox(currentBox, _p.SurfaceContainerLowest, _p.OutlineVariant));

        grid.Put(pickers, 0, 0);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        var hint = Ui.Label("↑/↓ select · Enter inspect", Type.MonoSm, _p.OnSurfaceVariant);
        right.Children.Add(hint);

        var identityStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var identityRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        identityRow.Children.Add(Ui.Label("Identity key:", Type.LabelSm, _p.OnSurfaceVariant));
        _identityPicker = Ui.Picker(
            [.. IdentityOptions.All.Select(o => o.Label)],
            IdentityIndex(_state.Identity),
            170,
            _p,
            index =>
            {
                if (_suppressPickers)
                {
                    return;
                }

                if (index < 0 || index >= IdentityOptions.All.Count)
                {
                    return;
                }

                _state.Identity = IdentityOptions.All[index];
                _state.SortColumn = DiffSortColumn.DurationDelta;
                _state.SortDescending = true;
                _exampleLabel.Text = $"Example: {_state.Identity.Example}";
                OnComparisonInputChanged();
            });
        identityRow.Children.Add(_identityPicker);
        identityStack.Children.Add(identityRow);
        _exampleLabel = Ui.Label($"Example: {_state.Identity.Example}", Type.MonoSm, _p.OnSurfaceVariant);
        identityStack.Children.Add(_exampleLabel);
        right.Children.Add(identityStack);

        grid.Put(right, 2, 0);
        return new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(12, 8), Child = grid };
    }

    private string DocLabel(RunDocument doc)
        => $"{doc.FileName} · {ValueFormatter.FormatDuration(doc.Analysis.Summary.TotalDuration, _settings.Duration)}";

    private RunDocument? IndexDoc(int index)
        => index >= 0 && index < _pickerDocs.Count ? _pickerDocs[index] : null;

    private static int IdentityIndex(IdentityOption option)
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

    private void Swap()
    {
        (_state.Baseline, _state.Current) = (_state.Current, _state.Baseline);
        SyncPickers();
        OnComparisonInputChanged();
    }

    private void SyncPickers()
    {
        _suppressPickers = true;
        _baselinePicker.SelectedIndex = _state.Baseline is null ? -1 : _pickerDocs.IndexOf(_state.Baseline);
        _currentPicker.SelectedIndex = _state.Current is null ? -1 : _pickerDocs.IndexOf(_state.Current);
        _suppressPickers = false;
    }

    private void OnComparisonInputChanged()
    {
        _state.Rows = [];
        _state.SelectedIdentity = null;
        _ = RecomputeAsync();
    }

    private Grid BuildBody()
    {
        var body = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            Background = Ui.Brush(_p.SurfaceContainerLowest),
        };

        _tableHost = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(_p.SurfaceContainerLowest),
        };
        _tableHeaderHost = new ContentControl { Background = Ui.Brush(_p.SurfaceContainer) };
        _tableHost.Put(Ui.WithBottomHairline(_tableHeaderHost, _p.OutlineVariant), 0, 0);

        _table = new ListBox
        {
            SelectionMode = SelectionMode.Single,
            AutoScrollToSelectedItem = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            ItemContainerTheme = Ui.RowItemTheme,
            ItemTemplate = new FuncDataTemplate<DiffRowVm>((vm, _) => vm is null ? null : BuildDiffRow(vm)),
        };
        _tableHost.Put(_table, 0, 1);

        _tableEmptyHost = new ContentControl();
        _tableHost.Put(_tableEmptyHost, 0, 1);
        body.Put(_tableHost, 0, 0);

        _inspectorColumn = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Px(1), Metrics.Px(Metrics.DiffInspectorWidth)),
            IsVisible = _state.InspectorVisible,
        };
        _inspectorColumn.Put(Ui.VHairline(_p.OutlineVariant), 0, 0);
        _inspectorHost = new ContentControl();
        _inspectorColumn.Put(_inspectorHost, 1, 0);
        body.Put(_inspectorColumn, 1, 0);

        return body;
    }

    private static GridLength[] DiffColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(120), Metrics.Px(100), Metrics.Px(120)];

    private void RebuildBody()
    {
        var baseline = _state.Baseline;
        var current = _state.Current;

        if (baseline is null || current is null)
        {
            _table.IsVisible = false;
            _tableHeaderHost.IsVisible = false;
            _tableEmptyHost.IsVisible = true;
            _tableEmptyHost.Content = BuildEmptyState();
            RebuildInspector();
            return;
        }

        if (_state.Rows.Count == 0)
        {
            _table.IsVisible = false;
            _tableHeaderHost.IsVisible = false;
            _tableEmptyHost.IsVisible = true;
            _tableEmptyHost.Content = BuildMessage(_state.Computing ? "Computing diff…" : "No spans in either snapshot.");
            RebuildInspector();
            return;
        }

        _table.IsVisible = true;
        _tableHeaderHost.IsVisible = true;
        _tableEmptyHost.IsVisible = false;
        RebuildTableHeader();

        _rowVms = [.. _state.Rows.Select(r => new DiffRowVm(r, _p, _settings))];
        _table.ItemsSource = _rowVms;
        _selectedRow = null;
        if (_state.SelectedIdentity is not null)
        {
            _selectedRow = _rowVms.FirstOrDefault(v => v.Identity == _state.SelectedIdentity);
        }

        _selectedRow ??= _rowVms.FirstOrDefault();
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = true;
            _state.SelectedIdentity = _selectedRow.Identity;
        }

        RebuildInspector();
    }

    private void UpdateBusy()
    {
        if (_state.Computing && _state.Rows.Count == 0)
        {
            RebuildBody();
        }
    }

    private StackPanel BuildEmptyState()
    {
        var panel = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        panel.Children.Add(Ui.Icon(Icons.CompareArrows, 24, _p.OnSurfaceVariant));
        panel.Children.Add(Ui.Label("Pick a baseline and a current snapshot to compare.", Type.HeadlineSm, _p.OnSurface));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(Ui.PrimaryButton("Choose baseline…", () => _ = _host.ChooseCompareSlotAsync(baselineSlot: true), _p));
        buttons.Children.Add(Ui.SecondaryButton("Choose current…", () => _ = _host.ChooseCompareSlotAsync(baselineSlot: false), _p));
        panel.Children.Add(buttons);
        return panel;
    }

    private TextBlock BuildMessage(string text)
    {
        var label = Ui.Label(text, Type.BodySm, _p.OnSurfaceVariant);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        return label;
    }

    private void RebuildTableHeader()
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(DiffColumns()) };
        grid.Put(SortHeader($"Identity ({_state.Identity.Label})", DiffSortColumn.Identity, TextAlignment.Left), 0, 0);
        grid.Put(SortHeader("Count Δ", DiffSortColumn.CountDelta, TextAlignment.Right), 1, 0);
        grid.Put(SortHeader("Duration Δ", DiffSortColumn.DurationDelta, TextAlignment.Right), 2, 0);
        grid.Put(SortHeader("CPU Δ", DiffSortColumn.CpuTimeDelta, TextAlignment.Right), 3, 0);
        grid.Put(SortHeader("Allocated Δ", DiffSortColumn.AllocatedBytesDelta, TextAlignment.Right), 4, 0);
        _tableHeaderHost.Content = new Border { Padding = new Thickness(0, 6), Child = grid };
    }

    private TextBlock SortHeader(string text, DiffSortColumn column, TextAlignment alignment)
    {
        var active = _state.SortColumn == column;
        var arrow = active ? (_state.SortDescending ? " ↓" : " ↑") : string.Empty;
        var label = Ui.Label(text + arrow, Type.LabelSm, active ? _p.Primary : _p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        label.Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
        Ui.Clickable(label, () => SortBy(column));
        return label;
    }

    private void SortBy(DiffSortColumn column)
    {
        if (_state.Rows.Count == 0)
        {
            return;
        }

        if (_state.SortColumn == column)
        {
            _state.SortDescending = !_state.SortDescending;
        }
        else
        {
            _state.SortColumn = column;
            _state.SortDescending = column != DiffSortColumn.Identity;
        }

        _state.Rows = DiffRows.Sort(_state.Rows, _state.SortColumn, _state.SortDescending);
        RebuildBody();
    }

    private Grid BuildDiffRow(DiffRowVm vm)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(DiffColumns()),
            Height = _settings.RowHeight,
        };

        var identityStack = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0),
        };
        var identity = new TextBlock
        {
            FontFamily = Fonts.Mono,
            FontWeight = FontWeight.Medium,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
        };
        identityStack.Children.Add(identity);

        var badgeLabel = new TextBlock
        {
            FontFamily = Fonts.Sans,
            FontWeight = FontWeight.Medium,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var badge = new Border
        {
            CornerRadius = new CornerRadius(Metrics.RadiusXs),
            Padding = new Thickness(6, 2),
            VerticalAlignment = VerticalAlignment.Center,
            Child = badgeLabel,
        };
        identityStack.Children.Add(badge);
        grid.Put(identityStack, 0, 0);

        var count = DeltaCell();
        var duration = DeltaCell();
        var cpu = DeltaCell();
        var allocated = DeltaCell();
        grid.Put(count, 1, 0);
        grid.Put(duration, 2, 0);
        grid.Put(cpu, 3, 0);
        grid.Put(allocated, 4, 0);

        void Apply()
        {
            grid.Background = Ui.Brush(vm.Background);
            identity.Text = vm.Identity;
            identity.Foreground = Ui.Brush(vm.IdentityColor);
            badge.IsVisible = vm.HasBadge;
            badge.Background = Ui.Brush(vm.BadgeBackground);
            badgeLabel.Text = vm.BadgeText;
            badgeLabel.Foreground = Ui.Brush(vm.BadgeForeground);
            count.Text = vm.CountText;
            count.Foreground = Ui.Brush(vm.CountColor);
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(vm.DurationColor);
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(vm.CpuColor);
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(vm.AllocatedColor);
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => SelectRow(vm), handCursor: false);
        return grid;
    }

    private static TextBlock DeltaCell()
    {
        return new TextBlock
        {
            FontFamily = Fonts.Mono,
            FontWeight = FontWeight.Medium,
            FontSize = 12,
            TextAlignment = TextAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Margin = new Thickness(0, 0, 12, 0),
        };
    }

    private void SelectRow(DiffRowVm? vm)
    {
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = false;
        }

        _selectedRow = vm;
        if (_selectedRow is not null)
        {
            _selectedRow.IsSelected = true;
            _state.SelectedIdentity = _selectedRow.Identity;
        }
        else
        {
            _state.SelectedIdentity = null;
        }

        RebuildInspector();
    }

    private void MoveSelection(int delta)
    {
        if (_state.Rows.Count == 0)
        {
            return;
        }

        var index = -1;
        if (_state.SelectedIdentity is not null)
        {
            for (var i = 0; i < _state.Rows.Count; i++)
            {
                if (_state.Rows[i].Identity == _state.SelectedIdentity)
                {
                    index = i;
                    break;
                }
            }
        }

        index = index < 0
            ? (delta >= 0 ? 0 : _state.Rows.Count - 1)
            : Math.Clamp(index + delta, 0, _state.Rows.Count - 1);
        var target = _state.Rows[index].Identity;
        var vm = _rowVms.FirstOrDefault(v => v.Identity == target);
        if (vm is not null)
        {
            SelectRow(vm);
            _table.ScrollIntoView(vm);
        }
    }

    private void RebuildInspector()
    {
        if (_inspectorHost is null)
        {
            return;
        }

        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Diff entry", Type.HeadlineSm, _p.OnSurface), 0, 0);

        var body = new StackPanel { Spacing = 16, Margin = new Thickness(12) };
        var row = _state.SelectedIdentity is null ? null : _state.Rows.FirstOrDefault(r => r.Identity == _state.SelectedIdentity);
        if (row is null)
        {
            body.Children.Add(Ui.Label("Select a diff entry to inspect it.", Type.BodySm, _p.OnSurfaceVariant, wrap: true));
        }
        else
        {
            BuildInspectorBody(body, header, row);
        }

        var grid = new Grid { RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star), Background = Ui.Brush(_p.SurfaceContainerLow) };
        var headerBox = new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, _p.OutlineVariant), 0, 0);
        grid.Put(new ScrollViewer { Content = body }, 0, 1);
        _inspectorHost.Content = grid;
    }

    private void BuildInspectorBody(StackPanel body, Grid header, DiffRow row)
    {
        var entry = row.Entry;
        var durationDelta = entry.DurationDelta.Ticks;
        var badgeBackground = durationDelta > 0
            ? _p.RegressionContainer
            : durationDelta < 0 ? _p.ImprovementContainer : _p.SurfaceContainerHigh;
        var badgeForeground = durationDelta > 0
            ? _p.OnRegressionContainer
            : durationDelta < 0 ? _p.OnImprovementContainer : _p.OnSurfaceVariant;
        var percentText = $"{ValueFormatter.FormatPercentDelta(entry.Baseline.Duration.Ticks, entry.Current.Duration.Ticks)} duration";
        var badge = Ui.Badge(percentText, badgeBackground, badgeForeground);
        badge.VerticalAlignment = VerticalAlignment.Center;
        header.Put(badge, 1, 0);

        body.Children.Add(Ui.Label(entry.Identity, Type.MonoLg, _p.OnSurface, wrap: true));
        var subtitle = row.Status switch
        {
            DiffRowStatus.CurrentOnly => "Only in the current snapshot",
            DiffRowStatus.BaselineOnly => "Only in the baseline snapshot",
            _ => $"Matched by {_state.Identity.Label} across both snapshots",
        };
        body.Children.Add(Ui.Label(subtitle, Type.BodySm, _p.OnSurfaceVariant));
        body.Children.Add(Ui.Hairline(_p.OutlineVariant));

        var metrics = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Px(78), Metrics.Px(78), Metrics.Px(112)),
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Auto, Metrics.Auto, Metrics.Auto, Metrics.Auto),
            RowSpacing = 4,
        };
        metrics.Put(MetricHeader("Metric", TextAlignment.Left), 0, 0);
        metrics.Put(MetricHeader("Baseline", TextAlignment.Right), 1, 0);
        metrics.Put(MetricHeader("Current", TextAlignment.Right), 2, 0);
        metrics.Put(MetricHeader("Delta", TextAlignment.Right), 3, 0);

        MetricRow(metrics, 1, "Count",
            ValueFormatter.FormatCount(entry.Baseline.Count),
            ValueFormatter.FormatCount(entry.Current.Count),
            ValueFormatter.FormatDeltaCount(entry.CountDelta),
            entry.CountDelta);
        MetricRow(metrics, 2, "Duration",
            ValueFormatter.FormatDuration(entry.Baseline.Duration, _settings.Duration),
            ValueFormatter.FormatDuration(entry.Current.Duration, _settings.Duration),
            ValueFormatter.FormatDeltaDuration(entry.DurationDelta, _settings.Duration),
            entry.DurationDelta.Ticks);
        MetricRow(metrics, 3, "CPU time",
            ValueFormatter.FormatDuration(entry.Baseline.CpuTime, _settings.Duration),
            ValueFormatter.FormatDuration(entry.Current.CpuTime, _settings.Duration),
            ValueFormatter.FormatDeltaDuration(entry.CpuTimeDelta, _settings.Duration),
            entry.CpuTimeDelta.Ticks);
        MetricRow(metrics, 4, "Allocated",
            ValueFormatter.FormatBytes(entry.Baseline.AllocatedBytes, _settings.Bytes),
            ValueFormatter.FormatBytes(entry.Current.AllocatedBytes, _settings.Bytes),
            ValueFormatter.FormatDeltaBytes(entry.AllocatedBytesDelta, _settings.Bytes),
            entry.AllocatedBytesDelta);
        body.Children.Add(metrics);

        if (_state.Current is not null)
        {
            var currentButton = Ui.PrimaryButton("Filter Current Explorer to spans", () => JumpTo(_state.Current, entry), _p, Icons.FilterAlt);
            currentButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            body.Children.Add(currentButton);
        }

        if (_state.Baseline is not null)
        {
            var baselineButton = Ui.SecondaryButton("Filter Baseline Explorer to spans", () => JumpTo(_state.Baseline, entry), _p);
            baselineButton.HorizontalAlignment = HorizontalAlignment.Stretch;
            body.Children.Add(baselineButton);
        }
    }

    private void MetricRow(Grid metrics, int row, string label, string baseline, string current, string delta, long deltaValue)
    {
        metrics.Put(Ui.Label(label, Type.BodySm, _p.OnSurface), 0, row);
        metrics.Put(MetricValue(baseline, _p.OnSurface), 1, row);
        metrics.Put(MetricValue(current, _p.OnSurface), 2, row);
        metrics.Put(MetricValue(delta, DeltaColor(deltaValue)), 3, row);
    }

    private TextBlock MetricHeader(string text, TextAlignment alignment)
    {
        var label = Ui.Label(text, Type.LabelSm, _p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        return label;
    }

    private static TextBlock MetricValue(string text, Color color)
    {
        var label = Ui.Label(text, Type.MonoSm, color);
        label.TextAlignment = TextAlignment.Right;
        return label;
    }

    private Color DeltaColor(long delta)
        => delta > 0 ? _p.Regression : delta < 0 ? _p.Improvement : _p.OnSurfaceVariant;

    private void JumpTo(RunDocument document, SpanDiffEntry entry)
    {
        var query = DiffRows.FilterQueryFor(entry.Identity, _state.Identity.Parts);
        _host.JumpToExplorer(document, query);
    }
}

public sealed class DiffRowVm : INotifyPropertyChanged
{
    private readonly Palette _p;
    private bool _selected;

    public DiffRowVm(DiffRow row, Palette palette, ViewerSettings settings)
    {
        _p = palette;
        Row = row;
        Identity = row.Identity;
        HasBadge = row.Status != DiffRowStatus.Matched;
        BadgeText = DiffRows.StatusLabel(row.Status);
        BadgeBackground = row.Status == DiffRowStatus.CurrentOnly ? palette.RegressionContainer : palette.SurfaceContainerHigh;
        BadgeForeground = row.Status == DiffRowStatus.CurrentOnly ? palette.OnRegressionContainer : palette.OnSurfaceVariant;

        var entry = row.Entry;
        CountText = ValueFormatter.FormatDeltaCount(entry.CountDelta);
        CountColor = DeltaColor(entry.CountDelta);
        DurationText = ValueFormatter.FormatDeltaDuration(entry.DurationDelta, settings.Duration);
        DurationColor = DeltaColor(entry.DurationDelta.Ticks);
        CpuText = ValueFormatter.FormatDeltaDuration(entry.CpuTimeDelta, settings.Duration);
        CpuColor = DeltaColor(entry.CpuTimeDelta.Ticks);
        AllocatedText = ValueFormatter.FormatDeltaBytes(entry.AllocatedBytesDelta, settings.Bytes);
        AllocatedColor = DeltaColor(entry.AllocatedBytesDelta);
    }

    public DiffRow Row { get; }

    public string Identity { get; }

    public bool HasBadge { get; }

    public string BadgeText { get; }

    public Color BadgeBackground { get; }

    public Color BadgeForeground { get; }

    public string CountText { get; }

    public Color CountColor { get; }

    public string DurationText { get; }

    public Color DurationColor { get; }

    public string CpuText { get; }

    public Color CpuColor { get; }

    public string AllocatedText { get; }

    public Color AllocatedColor { get; }

    public bool IsSelected
    {
        get => _selected;
        set
        {
            if (_selected == value)
            {
                return;
            }

            _selected = value;
            Raise(nameof(Background));
            Raise(nameof(IdentityColor));
        }
    }

    public Color Background => _selected ? _p.PrimaryContainer : Colors.Transparent;

    public Color IdentityColor => _selected ? _p.OnPrimaryContainer : _p.OnSurface;

    public event PropertyChangedEventHandler? PropertyChanged;

    private Color DeltaColor(long delta)
        => delta > 0 ? _p.Regression : delta < 0 ? _p.Improvement : _p.OnSurfaceVariant;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
