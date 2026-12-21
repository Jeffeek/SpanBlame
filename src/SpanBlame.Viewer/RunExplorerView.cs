using System.ComponentModel;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

/// <summary>Run Explorer: timeline, rollups / top consumers, filters, and the span inspector.</summary>
public sealed class RunExplorerView : UserControl, IShortcutTarget
{
    private const int _topConsumerLimit = 100;

    private static readonly string[] _kindLabels = ["Kind: All", "Server", "Client", "Internal", "Producer", "Consumer"];
    private static readonly ActivityKind?[] _kindValues = [null, ActivityKind.Server, ActivityKind.Client, ActivityKind.Internal, ActivityKind.Producer, ActivityKind.Consumer];

    private readonly MainPage _host;
    private readonly RunTabState _runTab;
    private readonly RunDocument _document;
    private readonly RunAnalysis _analysis;
    private readonly RunExplorerState _state;
    private readonly Palette _p;
    private readonly ViewerSettings _settings;

    private TimelineView _timeline = null!;
    private TextBox _searchEntry = null!;
    private ComboBox _kindPicker = null!;
    private TextBlock _windowPill = null!;
    private Border _windowPillBox = null!;
    private TextBlock _filterInfo = null!;
    private TextBlock _resetLink = null!;
    private Grid _warningHost = null!;
    private Grid _inspectorColumn = null!;
    private ContentControl _inspectorHost = null!;
    private ContentControl _bottomHeaderHost = null!;
    private Grid _bottomColumnsHost = null!;
    private ListBox _rollupsList = null!;
    private ListBox _topList = null!;
    private List<RollupRowVm> _rollupRows = [];
    private List<TopRowVm> _topRows = [];
    private RollupRowVm? _selectedRollup;
    private TopRowVm? _selectedTop;
    private bool _suppressFilterEvents;

    public RunExplorerView(MainPage host, RunTabState runTab, Palette palette, ViewerSettings settings)
    {
        _host = host;
        _runTab = runTab;
        _document = runTab.Document!;
        _analysis = _document.Analysis;
        _state = runTab.Explorer!;
        _p = palette;
        _settings = settings;
        Content = Build();
    }

    public bool HandleShortcut(ShortcutKind kind)
    {
        switch (kind)
        {
            case ShortcutKind.FocusSearch:
                _searchEntry.Focus();
                return true;
            case ShortcutKind.ToggleInspector:
                _state.InspectorVisible = !_state.InspectorVisible;
                _inspectorColumn.IsVisible = _state.InspectorVisible;
                return true;
            case ShortcutKind.Clear:
                ClearOneLevel();
                return true;
            case ShortcutKind.ZoomIn:
                _timeline.ZoomIn();
                return true;
            case ShortcutKind.ZoomOut:
                _timeline.ZoomOut();
                return true;
            case ShortcutKind.Fit:
                _timeline.Fit();
                return true;
            default:
                return false;
        }
    }

    private Grid Build()
    {
        var root = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Px(Metrics.ToolbarHeight), Metrics.Auto, Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(_p.Surface),
        };
        root.Put(Ui.WithBottomHairline(BuildToolbar(), _p.OutlineVariant), 0, 0);
        root.Put(BuildSummaryStrip(), 0, 1);
        _warningHost = new Grid();
        root.Put(_warningHost, 0, 2);
        root.Put(BuildWorkspace(), 0, 3);
        RebuildWarnings();
        return root;
    }

    private Border BuildToolbar()
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            ColumnSpacing = 12,
        };

        var left = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            ColumnSpacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            MaxWidth = 640,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        _searchEntry = new TextBox
        {
            PlaceholderText = "Filter by span name, source, or trace ID (Ctrl+F)",
            Text = _state.Query,
        };
        _searchEntry.TextChanged += (_, _) =>
        {
            if (_suppressFilterEvents)
            {
                return;
            }

            _state.Query = _searchEntry.Text ?? string.Empty;
            ApplyFilter();
        };
        left.Put(Ui.SearchBox(_searchEntry, _p), 0, 0);

        _kindPicker = Ui.Picker(_kindLabels, KindIndex(_state.Kind), 116, _p, index =>
        {
            if (_suppressFilterEvents)
            {
                return;
            }

            _state.Kind = index >= 0 && index < _kindValues.Length ? _kindValues[index] : null;
            ApplyFilter();
        });
        left.Put(Ui.PickerBox(_kindPicker, _p.SurfaceContainerLowest, _p.OutlineVariant), 1, 0);
        grid.Put(left, 0, 0);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        _windowPill = Ui.Label(string.Empty, Type.MonoSm, _p.OnSurfaceVariant);
        _windowPillBox = Ui.Box(_windowPill, _p.SurfaceContainerHigh, null, Metrics.RadiusXs, new Thickness(8, 4));
        _windowPillBox.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(_windowPillBox, "Selected time range — click to clear");
        Ui.Clickable(_windowPillBox, () =>
        {
            _state.Range = null;
            ApplyFilter();
        });
        right.Children.Add(_windowPillBox);

        _filterInfo = Ui.Label(string.Empty, Type.MonoSm, _p.OnSurfaceVariant);
        right.Children.Add(_filterInfo);

        _resetLink = Ui.Link("Reset", ClearAllFilters, _p.Primary, Type.LabelSm);
        right.Children.Add(_resetLink);

        right.Children.Add(Ui.SecondaryButton("Compare with…", () => _host.CompareWithDocument(_document), _p, Icons.CompareArrows));
        grid.Put(right, 1, 0);

        UpdateToolbarIndicators();
        return new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(12, 0), Child = grid };
    }

    private Grid BuildSummaryStrip()
    {
        var summary = _analysis.Summary;
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
        };

        var cells = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, VerticalAlignment = VerticalAlignment.Center };
        cells.Children.Add(Ui.StatCell("Spans", ValueFormatter.FormatCount(summary.SpanCount), _p));
        cells.Children.Add(Ui.StatCell("Total duration", ValueFormatter.FormatDuration(summary.TotalDuration, _settings.Duration), _p));
        cells.Children.Add(Ui.StatCell("CPU time", ValueFormatter.FormatDuration(summary.TotalCpuTime, _settings.Duration), _p));
        cells.Children.Add(Ui.StatCell("Allocated", ValueFormatter.FormatBytes(summary.TotalAllocatedBytes, _settings.Bytes), _p));
        cells.Children.Add(Ui.StatCell("Clock", ValueFormatter.FormatFrequency(summary.StopwatchFrequency), _p, secondary: true));
        grid.Put(cells, 0, 0);

        if (summary.OpenSpanCount > 0)
        {
            var badge = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Auto), ColumnSpacing = 12 };
            badge.Put(Ui.Icon(Icons.Warning, 15, _p.OnWarningContainer), 0, 0);
            badge.Put(Ui.Label($"{ValueFormatter.Plural(summary.OpenSpanCount, "open span", "open spans")} (endTimestamp = 0)", Type.LabelSm, _p.OnWarningContainer), 1, 0);
            badge.Put(Ui.Link("Isolate", () =>
            {
                _state.OpenOnly = true;
                ApplyFilter();
            }, _p.OnWarningContainer, Type.LabelSm, underline: true), 2, 0);
            var box = Ui.Box(badge, _p.WarningContainer, _p.Warning, Metrics.RadiusXs, new Thickness(12, 4));
            box.VerticalAlignment = VerticalAlignment.Center;
            grid.Put(box, 1, 0);
        }

        return Ui.WithBottomHairline(new Border { Background = Ui.Brush(_p.SurfaceContainerLowest), Padding = new Thickness(12, 8), Child = grid }, _p.OutlineVariant);
    }

    private void RebuildWarnings()
    {
        _warningHost.Children.Clear();
        var summary = _analysis.Summary;
        if (summary.HierarchyWarningCount <= 0)
        {
            return;
        }

        var n = summary.HierarchyWarningCount;
        var message = $"Hierarchy warning: {n} {(n == 1 ? "span references" : "spans reference")} a missing parent or form a cycle; shown at root level.";
        _warningHost.Children.Add(Ui.Banner(false, message, "Show affected", () =>
        {
            _state.AffectedOnly = true;
            ApplyFilter();
        }, _p));
    }

    private Grid BuildWorkspace()
    {
        if (_analysis.Summary.IsEmpty)
        {
            return BuildEmptyState();
        }

        var workspace = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            Background = Ui.Brush(_p.Surface),
        };

        var left = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.StarOf(42), Metrics.Px(1), Metrics.StarOf(58)),
        };
        left.Put(BuildTimelinePane(), 0, 0);
        left.Put(Ui.Hairline(_p.OutlineVariant), 0, 1);
        left.Put(BuildBottomPane(), 0, 2);
        workspace.Put(left, 0, 0);

        _inspectorColumn = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Px(1), Metrics.Px(Metrics.InspectorWidth)),
            IsVisible = _state.InspectorVisible,
        };
        _inspectorColumn.Put(Ui.VHairline(_p.OutlineVariant), 0, 0);
        _inspectorHost = new ContentControl();
        _inspectorColumn.Put(_inspectorHost, 1, 0);
        workspace.Put(_inspectorColumn, 1, 0);

        RebuildInspector();
        return workspace;
    }

    private Grid BuildEmptyState()
    {
        var summary = _analysis.Summary;
        var card = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        card.Children.Add(Ui.Icon(Icons.Inbox, 24, _p.OnSurfaceVariant));
        card.Children.Add(Ui.Label("No spans in this snapshot", Type.HeadlineSm, _p.OnSurface));
        card.Children.Add(Ui.Label(
            $"{_document.FileName} is valid (version 1, {ValueFormatter.FormatFrequency(summary.StopwatchFrequency)}) but recorded 0 spans.",
            Type.BodySm,
            _p.OnSurfaceVariant,
            wrap: true));
        var close = Ui.SecondaryButton("Close tab", () => _host.CloseRunTab(_runTab), _p);
        close.HorizontalAlignment = HorizontalAlignment.Center;
        card.Children.Add(close);
        var root = new Grid { Background = Ui.Brush(_p.Surface) };
        root.Children.Add(card);
        return root;
    }

    private Grid BuildTimelinePane()
    {
        var grid = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(_p.SurfaceContainerLowest),
        };

        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Timeline · relative to earliest start (+0.00 ms)", Type.HeadlineSm, _p.OnSurface), 0, 0);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var hint = Ui.Label("Shift+Drag to range · 0 to fit", Type.MonoSm, _p.OnSurfaceVariant);
        hint.Margin = new Thickness(0, 0, 8, 0);
        controls.Children.Add(hint);
        controls.Children.Add(SmallButton("−", "Zoom out", () => _timeline.ZoomOut()));
        controls.Children.Add(SmallButton("+", "Zoom in", () => _timeline.ZoomIn()));
        controls.Children.Add(SmallButton("Fit", "Fit timeline to window", () => _timeline.Fit(), mono: false));
        header.Put(controls, 1, 0);
        var headerBox = new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, _p.OutlineVariant), 0, 0);

        _timeline = new TimelineView(_analysis, _state, _p, _settings);
        _timeline.SelectionChanged += spanId => SelectSpan(spanId, fromTimeline: true);
        _timeline.BrushChanged += range =>
        {
            _state.Range = range;
            ApplyFilter();
        };
        grid.Put(_timeline, 0, 1);
        return grid;
    }

    private Border SmallButton(string text, string tooltip, Action onClick, bool mono = true)
    {
        var label = Ui.Label(text, mono ? Type.MonoSm : Type.LabelSm, _p.OnSurface);
        var box = Ui.Box(label, _p.SurfaceContainerLowest, _p.OutlineVariant, Metrics.RadiusXs, new Thickness(8, 2));
        box.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(box, tooltip);
        return Ui.Clickable(box, onClick);
    }

    private Grid BuildBottomPane()
    {
        var grid = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Px(Metrics.PaneHeaderHeight), Metrics.Px(26), Metrics.Star),
            Background = Ui.Brush(_p.SurfaceContainerLowest),
        };

        _bottomHeaderHost = new ContentControl();
        grid.Put(Ui.WithBottomHairline(_bottomHeaderHost, _p.OutlineVariant), 0, 0);

        _bottomColumnsHost = new Grid { Background = Ui.Brush(_p.SurfaceContainer) };
        grid.Put(Ui.WithBottomHairline(_bottomColumnsHost, _p.OutlineVariant), 0, 1);

        _rollupsList = BuildList();
        _rollupsList.ItemTemplate = new FuncDataTemplate<RollupRowVm>((vm, _) => vm is null ? null : BuildRollupRow(vm));
        _topList = BuildList();
        _topList.ItemTemplate = new FuncDataTemplate<TopRowVm>((vm, _) => vm is null ? null : BuildTopRow(vm));
        grid.Put(_rollupsList, 0, 2);
        grid.Put(_topList, 0, 2);

        RebuildBottom();
        return grid;
    }

    private static ListBox BuildList()
    {
        return new ListBox
        {
            SelectionMode = SelectionMode.Single,
            AutoScrollToSelectedItem = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            ItemContainerTheme = Ui.RowItemTheme,
        };
    }

    private static GridLength[] RollupColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(130), Metrics.Px(110), Metrics.Px(110)];

    private static GridLength[] TopColumns() => [Metrics.Star, Metrics.Px(120), Metrics.Px(110), Metrics.Px(110)];

    private Grid BuildRollupRow(RollupRowVm vm)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(RollupColumns()),
            Height = _settings.RowHeight,
        };

        var name = CellLabel(TextAlignment.Left);
        name.FontFamily = Fonts.Sans;
        name.FontWeight = FontWeight.Normal;
        var count = CellLabel(TextAlignment.Right);
        var duration = CellLabel(TextAlignment.Right);
        var cpu = CellLabel(TextAlignment.Right);
        var allocated = CellLabel(TextAlignment.Right);
        grid.Put(name, 0, 0);
        grid.Put(count, 1, 0);
        grid.Put(duration, 2, 0);
        grid.Put(cpu, 3, 0);
        grid.Put(allocated, 4, 0);

        void Apply()
        {
            grid.Background = Ui.Brush(vm.Background);
            name.Text = vm.Name;
            name.Foreground = Ui.Brush(vm.NameColor);
            count.Text = vm.CountText;
            count.Foreground = Ui.Brush(vm.PrimaryTextColor);
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(vm.DurationColor);
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(vm.MutedTextColor);
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(vm.MutedTextColor);
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => OnRollupRowTapped(vm), handCursor: false);
        return grid;
    }

    private Grid BuildTopRow(TopRowVm vm)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(TopColumns()),
            Height = _settings.RowHeight,
        };

        var name = CellLabel(TextAlignment.Left);
        name.FontFamily = Fonts.Sans;
        name.FontWeight = FontWeight.Normal;
        var duration = CellLabel(TextAlignment.Right);
        var cpu = CellLabel(TextAlignment.Right);
        var allocated = CellLabel(TextAlignment.Right);
        grid.Put(name, 0, 0);
        grid.Put(duration, 1, 0);
        grid.Put(cpu, 2, 0);
        grid.Put(allocated, 3, 0);

        void Apply()
        {
            grid.Background = Ui.Brush(vm.Background);
            name.Text = vm.Name;
            name.Foreground = Ui.Brush(vm.NameColor);
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(vm.PrimaryTextColor);
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(vm.MutedTextColor);
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(vm.MutedTextColor);
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => SelectSpan(vm.SpanId), handCursor: false);
        return grid;
    }

    private static TextBlock CellLabel(TextAlignment alignment)
    {
        return new TextBlock
        {
            FontFamily = Fonts.Mono,
            FontWeight = FontWeight.Medium,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = alignment,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextWrapping = TextWrapping.NoWrap,
            Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0),
        };
    }

    private void RebuildBottom()
    {
        var isRollups = _state.BottomTab == 0;

        // Tab strip + right-hand meta / metric toggle
        var header = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(_p.SurfaceContainerLow),
        };
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        tabs.Children.Add(BuildBottomTab("Rollups", 0, isRollups));
        tabs.Children.Add(BuildBottomTab("Top consumers", 1, !isRollups));
        header.Put(tabs, 0, 0);

        if (isRollups)
        {
            var meta = Ui.Label($"{_state.View.Rollups.Count} distinct names · sorted by Duration", Type.MonoSm, _p.OnSurfaceVariant);
            meta.HorizontalAlignment = HorizontalAlignment.Right;
            meta.Margin = new Thickness(0, 0, 12, 0);
            header.Put(meta, 1, 0);
        }
        else
        {
            var toggles = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0),
            };
            toggles.Children.Add(MetricLink("Duration", SpanCostMetric.Duration));
            toggles.Children.Add(MetricLink("CPU time", SpanCostMetric.CpuTime));
            toggles.Children.Add(MetricLink("Allocated bytes", SpanCostMetric.AllocatedBytes));
            header.Put(toggles, 1, 0);
        }

        _bottomHeaderHost.Content = header;

        // Column headers
        _bottomColumnsHost.Children.Clear();
        if (isRollups)
        {
            _bottomColumnsHost.ColumnDefinitions = Ui.Columns(RollupColumns());
            _bottomColumnsHost.Put(ColumnHeader("Span name", TextAlignment.Left, false), 0, 0);
            _bottomColumnsHost.Put(ColumnHeader("Count", TextAlignment.Right, false), 1, 0);
            _bottomColumnsHost.Put(ColumnHeader("Total duration ↓", TextAlignment.Right, true), 2, 0);
            _bottomColumnsHost.Put(ColumnHeader("Total CPU", TextAlignment.Right, false), 3, 0);
            _bottomColumnsHost.Put(ColumnHeader("Allocated", TextAlignment.Right, false), 4, 0);

            _rollupRows = [.. _state.View.Rollups.Select(r => new RollupRowVm(r, _p, _settings))];
            _rollupsList.ItemsSource = _rollupRows;
            _rollupsList.IsVisible = true;
            _topList.IsVisible = false;
            _selectedTop = null;
            SyncRollupSelection();
        }
        else
        {
            _bottomColumnsHost.ColumnDefinitions = Ui.Columns(TopColumns());
            _bottomColumnsHost.Put(ColumnHeader("Span name", TextAlignment.Left, false), 0, 0);
            _bottomColumnsHost.Put(ColumnHeader(_state.Metric == SpanCostMetric.Duration ? "Duration ↓" : "Duration", TextAlignment.Right, _state.Metric == SpanCostMetric.Duration), 1, 0);
            _bottomColumnsHost.Put(ColumnHeader(_state.Metric == SpanCostMetric.CpuTime ? "CPU time ↓" : "CPU time", TextAlignment.Right, _state.Metric == SpanCostMetric.CpuTime), 2, 0);
            _bottomColumnsHost.Put(ColumnHeader(_state.Metric == SpanCostMetric.AllocatedBytes ? "Allocated ↓" : "Allocated", TextAlignment.Right, _state.Metric == SpanCostMetric.AllocatedBytes), 3, 0);

            var top = _state.View.GetTopConsumers(_state.Metric, _topConsumerLimit);
            _topRows = [.. top.Select(s => new TopRowVm(s, _p, _settings))];
            _topList.ItemsSource = _topRows;
            _topList.IsVisible = true;
            _rollupsList.IsVisible = false;
            _selectedRollup = null;
            SyncTopSelection();
        }
    }

    private StackPanel BuildBottomTab(string text, int index, bool active)
    {
        var stack = new StackPanel { Spacing = 0 };
        var label = Ui.Label(text, Type.LabelMd, active ? _p.Primary : _p.OnSurfaceVariant);
        label.Margin = new Thickness(16, 6);
        stack.Children.Add(label);
        stack.Children.Add(new Border
        {
            Height = 2,
            Background = active ? Ui.Brush(_p.Primary) : Brushes.Transparent,
        });
        Ui.Clickable(stack, () =>
        {
            if (_state.BottomTab == index)
            {
                return;
            }

            _state.BottomTab = index;
            RebuildBottom();
        });
        return stack;
    }

    private TextBlock MetricLink(string text, SpanCostMetric metric)
    {
        var active = _state.Metric == metric;
        return Ui.Link(text, () =>
        {
            if (_state.Metric == metric)
            {
                return;
            }

            _state.Metric = metric;
            RebuildBottom();
        }, active ? _p.Primary : _p.OnSurfaceVariant, Type.LabelSm);
    }

    private TextBlock ColumnHeader(string text, TextAlignment alignment, bool active)
    {
        var label = Ui.Label(text, Type.LabelSm, active ? _p.Primary : _p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        label.Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
        return label;
    }

    private void OnRollupRowTapped(RollupRowVm vm)
    {
        var span = _state.View.Spans.FirstOrDefault(s => s.Name == vm.Name);
        if (span is not null)
        {
            SelectSpan(span.Id);
        }
    }

    private void SelectSpan(long? spanId, bool fromTimeline = false)
    {
        _state.SelectedSpanId = spanId;
        SyncSelectionHighlight();
        if (spanId is { } id && !fromTimeline)
        {
            _timeline.EnsureVisible(id);
        }

        _timeline.Refresh();
        RebuildInspector();
    }

    private void SyncSelectionHighlight()
    {
        if (_selectedRollup is not null)
        {
            _selectedRollup.IsSelected = false;
            _selectedRollup = null;
        }

        if (_selectedTop is not null)
        {
            _selectedTop.IsSelected = false;
            _selectedTop = null;
        }

        if (_state.SelectedSpanId is not { } id)
        {
            return;
        }

        var span = _state.View.Spans.FirstOrDefault(s => s.Id == id);
        if (span is null)
        {
            return;
        }

        _selectedRollup = _rollupRows.FirstOrDefault(r => r.Name == span.Name);
        if (_selectedRollup is not null)
        {
            _selectedRollup.IsSelected = true;
        }

        _selectedTop = _topRows.FirstOrDefault(r => r.SpanId == id);
        if (_selectedTop is not null)
        {
            _selectedTop.IsSelected = true;
        }
    }

    private void SyncRollupSelection()
    {
        if (_selectedRollup is not null)
        {
            _selectedRollup.IsSelected = false;
            _selectedRollup = null;
        }

        if (_state.SelectedSpanId is { } id)
        {
            var span = _state.View.Spans.FirstOrDefault(s => s.Id == id);
            _selectedRollup = span is null ? null : _rollupRows.FirstOrDefault(r => r.Name == span.Name);
            if (_selectedRollup is not null)
            {
                _selectedRollup.IsSelected = true;
            }
        }
    }

    private void SyncTopSelection()
    {
        if (_selectedTop is not null)
        {
            _selectedTop.IsSelected = false;
            _selectedTop = null;
        }

        if (_state.SelectedSpanId is { } id)
        {
            _selectedTop = _topRows.FirstOrDefault(r => r.SpanId == id);
            if (_selectedTop is not null)
            {
                _selectedTop.IsSelected = true;
            }
        }
    }

    private void ApplyFilter()
    {
        _state.Recompute(_analysis);
        if (_state.SelectedSpanId is { } id && _state.View.Spans.All(s => s.Id != id))
        {
            _state.SelectedSpanId = null;
        }

        RebuildWarnings();
        RebuildBottom();
        UpdateToolbarIndicators();
        _timeline.Refresh();
        RebuildInspector();
    }

    private void ClearAllFilters()
    {
        _state.ClearFilters();
        _suppressFilterEvents = true;
        _searchEntry.Text = string.Empty;
        _kindPicker.SelectedIndex = 0;
        _suppressFilterEvents = false;
        ApplyFilter();
    }

    private void ClearOneLevel()
    {
        if (_state.Range is not null)
        {
            _state.Range = null;
            ApplyFilter();
            return;
        }

        if (_state.SubtreeRootId is not null)
        {
            _state.SubtreeRootId = null;
            ApplyFilter();
            return;
        }

        if (_state.ToFilter().IsActive)
        {
            ClearAllFilters();
        }
    }

    private void UpdateToolbarIndicators()
    {
        if (_state.Range is { } range)
        {
            _windowPill.Text = $"Window: {ValueFormatter.FormatRelative(range.Start, _settings.Duration)} – {ValueFormatter.FormatRelative(range.End, _settings.Duration)}";
            _windowPillBox.IsVisible = true;
        }
        else
        {
            _windowPillBox.IsVisible = false;
        }

        var active = _state.ToFilter().ActiveCount;
        _filterInfo.Text = active > 0 ? $"{active} filter{(active == 1 ? string.Empty : "s")}" : string.Empty;
        _resetLink.IsVisible = active > 0;
    }

    private void RebuildInspector()
    {
        if (_inspectorHost is null)
        {
            return;
        }

        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Span detail", Type.HeadlineSm, _p.OnSurface), 0, 0);
        var hint = Ui.Link("Ctrl+I", () => HandleShortcut(ShortcutKind.ToggleInspector), _p.OnSurfaceVariant, Type.MonoSm);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        header.Put(hint, 1, 0);

        var body = new StackPanel { Spacing = 16, Margin = new Thickness(12) };
        var span = _state.SelectedSpanId is { } id
            ? _state.View.Spans.FirstOrDefault(s => s.Id == id) ?? _document.Snapshot.Spans.FirstOrDefault(s => s.Id == id)
            : null;
        if (span is null)
        {
            body.Children.Add(Ui.Label("Select a span in the timeline or a table to inspect it.", Type.BodySm, _p.OnSurfaceVariant, wrap: true));
        }
        else
        {
            BuildInspectorBody(body, span);
        }

        var grid = new Grid { RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star), Background = Ui.Brush(_p.SurfaceContainerLow) };
        var headerBox = new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, _p.OutlineVariant), 0, 0);
        grid.Put(new ScrollViewer { Content = body }, 0, 1);
        _inspectorHost.Content = grid;
    }

    private void BuildInspectorBody(StackPanel body, SpanRecord span)
    {
        var isOpen = span.EndTimestamp == 0;
        var row = _analysis.Rows.FirstOrDefault(r => r.Span.Id == span.Id);

        // Title
        var titleGrid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto), ColumnSpacing = 4 };
        titleGrid.Put(Ui.Label(span.Name, Type.HeadlineMd, _p.OnSurface, wrap: true), 0, 0);
        var copyName = Ui.Icon(Icons.ContentCopy, 14, _p.OnSurfaceVariant);
        ToolTip.SetTip(copyName, "Copy span name");
        Ui.Clickable(copyName, () => CopyText(span.Name));
        titleGrid.Put(copyName, 1, 0);
        body.Children.Add(titleGrid);
        body.Children.Add(Ui.Label($"{span.Source} · {span.Kind} · ledger #{span.Id}", Type.MonoSm, _p.OnSurfaceVariant));
        body.Children.Add(Ui.Hairline(_p.OutlineVariant));

        // Fields
        var fields = new StackPanel { Spacing = 8 };
        Field(fields, "Relative start", Value(ValueFormatter.FormatRelative(_analysis.RelativeStart(span), _settings.Duration), _p.OnSurface));
        Field(fields, "Duration", isOpen
            ? Value("open", _p.Warning)
            : Value(ValueFormatter.FormatDuration(span.Duration, _settings.Duration), _p.OnSurface));
        Field(fields, "CPU time", Value(ValueFormatter.FormatDuration(span.CpuTime, _settings.Duration), _p.OnSurface));
        Field(fields, "Allocated", Value(ValueFormatter.FormatBytes(span.AllocatedBytes, _settings.Bytes), _p.OnSurface));

        if (span.ParentId != 0 && _document.Snapshot.Spans.FirstOrDefault(s => s.Id == span.ParentId) is { } parent)
        {
            var link = Ui.Link($"#{parent.Id} {parent.Name}", () => SelectSpan(parent.Id), _p.Primary, Type.MonoSm, underline: true);
            link.HorizontalAlignment = HorizontalAlignment.Right;
            Field(fields, "Parent", link);
        }
        else
        {
            Field(fields, "Parent", Value("—", _p.OnSurfaceVariant));
        }

        Field(fields, "Children", Value(ValueFormatter.FormatCount(row?.ChildCount ?? 0), _p.OnSurface));
        body.Children.Add(fields);

        // Raw capture data
        body.Children.Add(Ui.Hairline(_p.OutlineVariant));
        var raw = new StackPanel { Spacing = 4 };
        raw.Children.Add(Ui.Label("Raw capture ticks & IDs", Type.LabelSm, _p.OnSurfaceVariant));
        var traceHex = span.TraceId == default ? "—" : span.TraceId.ToHexString();
        var spanHex = span.SpanId == default ? "—" : span.SpanId.ToHexString();
        raw.Children.Add(RawLine($"traceId: {traceHex}", span.TraceId == default ? null : traceHex));
        raw.Children.Add(RawLine($"spanId: {spanHex}", span.SpanId == default ? null : spanHex));
        raw.Children.Add(RawLine($"durationTicks: {ValueFormatter.FormatTicks(span.Duration.Ticks)}", null));
        raw.Children.Add(RawLine($"allocatedBytes: {ValueFormatter.FormatCount(span.AllocatedBytes)}", null));
        raw.Children.Add(RawLine($"cpuTicks: {ValueFormatter.FormatCount(span.CpuTicks)}", null));
        body.Children.Add(raw);

        // Subtree action
        var subtreeActive = _state.SubtreeRootId == span.Id;
        var subtreeButton = Ui.SecondaryButton(
            subtreeActive ? "Clear subtree" : "Filter to subtree",
            () =>
            {
                _state.SubtreeRootId = subtreeActive ? null : span.Id;
                ApplyFilter();
            },
            _p,
            Icons.AccountTree);
        body.Children.Add(subtreeButton);
    }

    private void Field(StackPanel fields, string label, Control value)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        grid.Put(Ui.Label(label, Type.LabelSm, _p.OnSurfaceVariant), 0, 0);
        grid.Put(value, 1, 0);
        fields.Children.Add(grid);
    }

    private static TextBlock Value(string text, Color color)
    {
        var label = Ui.Label(text, Type.MonoMd, color);
        label.TextAlignment = TextAlignment.Right;
        return label;
    }

    private Grid RawLine(string text, string? copyValue)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto), ColumnSpacing = 4 };
        grid.Put(Ui.Label(text, Type.MonoSm, _p.OnSurfaceVariant), 0, 0);
        if (copyValue is not null)
        {
            var copy = Ui.Icon(Icons.ContentCopy, 14, _p.OnSurfaceVariant);
            ToolTip.SetTip(copy, "Copy to clipboard");
            Ui.Clickable(copy, () => CopyText(copyValue));
            grid.Put(copy, 1, 0);
        }

        return grid;
    }

    private void CopyText(string text)
    {
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard is not null)
        {
            _ = clipboard.SetTextAsync(text);
        }
    }

    private static int KindIndex(ActivityKind? kind)
    {
        for (var i = 0; i < _kindValues.Length; i++)
        {
            if (_kindValues[i] == kind)
            {
                return i;
            }
        }

        return 0;
    }
}

public sealed class RollupRowVm : INotifyPropertyChanged
{
    private readonly Palette _p;
    private bool _selected;

    public RollupRowVm(RollupRow row, Palette palette, ViewerSettings settings)
    {
        _p = palette;
        Name = row.Name;
        CountText = ValueFormatter.FormatCount(row.Count);
        DurationIsOpen = row.HasOpenSpans;
        DurationText = row.HasOpenSpans ? "open" : ValueFormatter.FormatDuration(row.TotalDuration, settings.Duration);
        CpuText = ValueFormatter.FormatDuration(row.TotalCpuTime, settings.Duration);
        AllocatedText = ValueFormatter.FormatBytes(row.TotalAllocatedBytes, settings.Bytes);
    }

    public string Name { get; }

    public string CountText { get; }

    public string DurationText { get; }

    public bool DurationIsOpen { get; }

    public string CpuText { get; }

    public string AllocatedText { get; }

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
            Raise(nameof(NameColor));
            Raise(nameof(PrimaryTextColor));
            Raise(nameof(MutedTextColor));
            Raise(nameof(DurationColor));
        }
    }

    public Color Background => _selected ? _p.PrimaryContainer : Colors.Transparent;

    public Color NameColor => _selected ? _p.OnPrimaryContainer : _p.OnSurface;

    public Color PrimaryTextColor => _selected ? _p.OnPrimaryContainer : _p.OnSurface;

    public Color MutedTextColor => _selected ? _p.OnPrimaryContainer : _p.OnSurfaceVariant;

    public Color DurationColor => DurationIsOpen ? _p.Warning : PrimaryTextColor;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

public sealed class TopRowVm : INotifyPropertyChanged
{
    private readonly Palette _p;
    private bool _selected;

    public TopRowVm(SpanRecord span, Palette palette, ViewerSettings settings)
    {
        _p = palette;
        SpanId = span.Id;
        Name = span.Name;
        DurationText = span.EndTimestamp == 0 ? "open" : ValueFormatter.FormatDuration(span.Duration, settings.Duration);
        DurationIsOpen = span.EndTimestamp == 0;
        CpuText = ValueFormatter.FormatDuration(span.CpuTime, settings.Duration);
        AllocatedText = ValueFormatter.FormatBytes(span.AllocatedBytes, settings.Bytes);
    }

    public long SpanId { get; }

    public string Name { get; }

    public string DurationText { get; }

    public bool DurationIsOpen { get; }

    public string CpuText { get; }

    public string AllocatedText { get; }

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
            Raise(nameof(NameColor));
            Raise(nameof(PrimaryTextColor));
            Raise(nameof(MutedTextColor));
            Raise(nameof(DurationColor));
        }
    }

    public Color Background => _selected ? _p.PrimaryContainer : Colors.Transparent;

    public Color NameColor => _selected ? _p.OnPrimaryContainer : _p.OnSurface;

    public Color PrimaryTextColor => _selected ? _p.OnPrimaryContainer : _p.OnSurface;

    public Color MutedTextColor => _selected ? _p.OnPrimaryContainer : _p.OnSurfaceVariant;

    public Color DurationColor => DurationIsOpen ? _p.Warning : PrimaryTextColor;

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Raise(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
