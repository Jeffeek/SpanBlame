using System.ComponentModel;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Run Explorer view: bound timeline, tables, filters, and span inspector.</summary>
public sealed class RunExplorerView : UserControl
{
    private RunExplorerViewModel? _vm;
    private bool _subscribed;
    private TextBox _searchEntry = null!;

    public RunExplorerView()
    {
        var p = Palette.Current;
        var root = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Px(Metrics.ToolbarHeight), Metrics.Auto, Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(p.Surface),
        };
        root.Put(Ui.WithBottomHairline(BuildToolbar(p), p.OutlineVariant), 0, 0);
        root.Put(BuildSummaryStrip(p), 0, 1);
        root.Put(BuildWarning(p), 0, 2);
        var content = new Grid();
        content.Children.Add(BuildEmptyState(p).WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsEmptySnapshot)));
        content.Children.Add(BuildWorkspace(p).WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasSpans)));
        root.Put(content, 0, 3);
        Content = root;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Detach();
        _vm = DataContext as RunExplorerViewModel;
        Attach();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Attach();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        Detach();
    }

    private void Attach()
    {
        if (_vm is null || _subscribed)
        {
            return;
        }

        _subscribed = true;
        _vm.FocusSearchRequested += OnFocusSearch;
    }

    private void Detach()
    {
        if (_vm is null || !_subscribed)
        {
            return;
        }

        _subscribed = false;
        _vm.FocusSearchRequested -= OnFocusSearch;
    }

    private void OnFocusSearch() => _searchEntry.Focus();

    private Border BuildToolbar(Palette p)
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
        _searchEntry = new TextBox { PlaceholderText = "Filter by span name, source, or trace ID (Ctrl+F)" };
        _searchEntry.WithBinding(TextBox.TextProperty, nameof(RunExplorerViewModel.Query), BindingMode.TwoWay);
        left.Put(Ui.SearchBox(_searchEntry, p), 0, 0);

        var kindPicker = Ui.Picker(p, 116)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(RunExplorerViewModel.KindLabels))
            .WithBinding(SelectingItemsControl.SelectedIndexProperty, nameof(RunExplorerViewModel.KindIndex), BindingMode.TwoWay);
        left.Put(Ui.PickerBox(kindPicker, p.SurfaceContainerLowest, p.OutlineVariant), 1, 0);
        grid.Put(left, 0, 0);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };

        var windowPill = Ui.BoundLabel(nameof(RunExplorerViewModel.WindowText), Type.MonoSm, p.OnSurfaceVariant);
        var windowPillBox = Ui.Box(windowPill, p.SurfaceContainerHigh, null, Metrics.RadiusXs, new Thickness(8, 4))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasWindow));
        windowPillBox.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(windowPillBox, "Selected time range — click to clear");
        Ui.Clickable(windowPillBox, () => Execute(vm => vm.ClearWindowCommand.Execute(null)));
        right.Children.Add(windowPillBox);

        right.Children.Add(Ui.BoundLabel(nameof(RunExplorerViewModel.FilterInfoText), Type.MonoSm, p.OnSurfaceVariant));

        var reset = Ui.Link("Reset", () => Execute(vm => vm.ResetFiltersCommand.Execute(null)), p.Primary, Type.LabelSm)
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasActiveFilters));
        right.Children.Add(reset);

        var compare = Ui.SecondaryButton("Compare with…", p, Icons.CompareArrows)
            .WithBinding(Button.CommandProperty, nameof(RunExplorerViewModel.CompareWithCommand));
        right.Children.Add(compare);
        grid.Put(right, 1, 0);

        return new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(12, 0), Child = grid };
    }

    private Grid BuildSummaryStrip(Palette p)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
        };

        var cells = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, VerticalAlignment = VerticalAlignment.Center };
        cells.Children.Add(Ui.BoundStatCell("Spans", nameof(RunExplorerViewModel.SpanCountText), p));
        cells.Children.Add(Ui.BoundStatCell("Total duration", nameof(RunExplorerViewModel.TotalDurationText), p));
        cells.Children.Add(Ui.BoundStatCell("CPU time", nameof(RunExplorerViewModel.CpuTimeText), p));
        cells.Children.Add(Ui.BoundStatCell("Allocated", nameof(RunExplorerViewModel.AllocatedText), p));
        cells.Children.Add(Ui.BoundStatCell("Clock", nameof(RunExplorerViewModel.ClockText), p, secondary: true));
        grid.Put(cells, 0, 0);

        var badge = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Auto), ColumnSpacing = 12 };
        badge.Put(Ui.Icon(Icons.Warning, 15, p.OnWarningContainer), 0, 0);
        badge.Put(Ui.BoundLabel(nameof(RunExplorerViewModel.OpenSpansText), Type.LabelSm, p.OnWarningContainer), 1, 0);
        badge.Put(
            Ui.Link("Isolate", () => Execute(vm => vm.IsolateOpenSpansCommand.Execute(null)), p.OnWarningContainer, Type.LabelSm, underline: true),
            2,
            0);
        var box = Ui.Box(badge, p.WarningContainer, p.Warning, Metrics.RadiusXs, new Thickness(12, 4))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasOpenSpans));
        box.VerticalAlignment = VerticalAlignment.Center;
        grid.Put(box, 1, 0);

        return Ui.WithBottomHairline(new Border { Background = Ui.Brush(p.SurfaceContainerLowest), Padding = new Thickness(12, 8), Child = grid }, p.OutlineVariant);
    }

    private Border BuildWarning(Palette p)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 8,
        };
        grid.Put(Ui.Icon(Icons.Warning, 18, p.Warning), 0, 0);
        grid.Put(Ui.BoundLabel(nameof(RunExplorerViewModel.HierarchyWarningText), Type.BodySm, p.OnWarningContainer, wrap: true), 1, 0);
        var showAffected = Ui.Link("Show affected", () => Execute(vm => vm.ShowAffectedCommand.Execute(null)), p.OnWarningContainer, Type.LabelSm, underline: true);
        showAffected.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Put(showAffected, 2, 0);
        return Ui.Box(grid, p.WarningContainer, p.Warning, 0, new Thickness(12, 8))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasHierarchyWarning));
    }

    private static Grid BuildEmptyState(Palette p)
    {
        var card = new StackPanel
        {
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        card.Children.Add(Ui.Icon(Icons.Inbox, 24, p.OnSurfaceVariant));
        card.Children.Add(Ui.Label("No spans in this snapshot", Type.HeadlineSm, p.OnSurface));
        card.Children.Add(Ui.BoundLabel(nameof(RunExplorerViewModel.EmptySnapshotText), Type.BodySm, p.OnSurfaceVariant, wrap: true));
        var close = Ui.SecondaryButton("Close tab", p).WithBinding(Button.CommandProperty, nameof(RunExplorerViewModel.CloseTabCommand));
        close.HorizontalAlignment = HorizontalAlignment.Center;
        card.Children.Add(close);
        var root = new Grid { Background = Ui.Brush(p.Surface) };
        root.Children.Add(card);
        return root;
    }

    private Grid BuildWorkspace(Palette p)
    {
        var workspace = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            Background = Ui.Brush(p.Surface),
        };

        var left = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.StarOf(42), Metrics.Px(1), Metrics.StarOf(58)),
        };
        left.Put(BuildTimelinePane(p), 0, 0);
        left.Put(Ui.Hairline(p.OutlineVariant), 0, 1);
        left.Put(BuildBottomPane(p), 0, 2);
        workspace.Put(left, 0, 0);

        var inspectorColumn = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Px(1), Metrics.Px(Metrics.InspectorWidth)),
        }.WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.InspectorVisible));
        inspectorColumn.Put(Ui.VHairline(p.OutlineVariant), 0, 0);
        inspectorColumn.Put(BuildInspector(p), 1, 0);
        workspace.Put(inspectorColumn, 1, 0);

        return workspace;
    }

    private Grid BuildTimelinePane(Palette p)
    {
        var grid = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(p.SurfaceContainerLowest),
        };

        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Timeline · relative to earliest start (+0.00 ms)", Type.HeadlineSm, p.OnSurface), 0, 0);

        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
        var hint = Ui.Label("Shift+Drag to range · 0 to fit", Type.MonoSm, p.OnSurfaceVariant);
        hint.Margin = new Thickness(0, 0, 8, 0);
        controls.Children.Add(hint);
        controls.Children.Add(SmallButton("−", "Zoom out", () => Execute(vm => vm.ZoomOut()), p));
        controls.Children.Add(SmallButton("+", "Zoom in", () => Execute(vm => vm.ZoomIn()), p));
        controls.Children.Add(SmallButton("Fit", "Fit timeline to window", () => Execute(vm => vm.Fit()), p, mono: false));
        header.Put(controls, 1, 0);
        var headerBox = new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, p.OutlineVariant), 0, 0);

        grid.Put(new TimelineView(), 0, 1);
        return grid;
    }

    private static Border SmallButton(string text, string tooltip, Action onClick, Palette p, bool mono = true)
    {
        var label = Ui.Label(text, mono ? Type.MonoSm : Type.LabelSm, p.OnSurface);
        var box = Ui.Box(label, p.SurfaceContainerLowest, p.OutlineVariant, Metrics.RadiusXs, new Thickness(8, 2));
        box.VerticalAlignment = VerticalAlignment.Center;
        ToolTip.SetTip(box, tooltip);
        return Ui.Clickable(box, onClick);
    }

    private Grid BuildBottomPane(Palette p)
    {
        var grid = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Px(Metrics.PaneHeaderHeight), Metrics.Px(26), Metrics.Star),
            Background = Ui.Brush(p.SurfaceContainerLowest),
        };

        var header = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(p.SurfaceContainerLow),
        };
        var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        tabs.Children.Add(BuildBottomTab("Rollups", 0, nameof(RunExplorerViewModel.IsRollupsTab), p));
        tabs.Children.Add(BuildBottomTab("Top consumers", 1, nameof(RunExplorerViewModel.IsTopTab), p));
        header.Put(tabs, 0, 0);

        var meta = Ui.BoundLabel(nameof(RunExplorerViewModel.RollupMetaText), Type.MonoSm, p.OnSurfaceVariant)
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsRollupsTab));
        meta.HorizontalAlignment = HorizontalAlignment.Right;
        meta.Margin = new Thickness(0, 0, 12, 0);
        header.Put(meta, 1, 0);

        var toggles = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        }.WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsTopTab));
        toggles.Children.Add(MetricLink("Duration", SpanCostMetric.Duration, nameof(RunExplorerViewModel.IsDurationMetric), p));
        toggles.Children.Add(MetricLink("CPU time", SpanCostMetric.CpuTime, nameof(RunExplorerViewModel.IsCpuMetric), p));
        toggles.Children.Add(MetricLink("Allocated bytes", SpanCostMetric.AllocatedBytes, nameof(RunExplorerViewModel.IsAllocatedMetric), p));
        header.Put(toggles, 1, 0);
        grid.Put(Ui.WithBottomHairline(header, p.OutlineVariant), 0, 0);

        var columnsHost = new Grid { Background = Ui.Brush(p.SurfaceContainer) };
        columnsHost.Children.Add(BuildRollupColumns(p).WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsRollupsTab)));
        columnsHost.Children.Add(BuildTopColumns(p).WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsTopTab)));
        grid.Put(Ui.WithBottomHairline(columnsHost, p.OutlineVariant), 0, 1);

        var rollupsList = BuildList<RollupRowViewModel>(BuildRollupRow)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(RunExplorerViewModel.RollupRows))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsRollupsTab));
        var topList = BuildList<TopConsumerRowViewModel>(BuildTopRow)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(RunExplorerViewModel.TopRows))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.IsTopTab));
        grid.Put(rollupsList, 0, 2);
        grid.Put(topList, 0, 2);
        return grid;
    }

    private StackPanel BuildBottomTab(string text, int index, string activePath, Palette p)
    {
        var stack = new StackPanel { Spacing = 0 };
        var label = Ui.Label(text, Type.LabelMd, p.OnSurfaceVariant)
            .WithBinding(TextBlock.ForegroundProperty, activePath, converter: Conv.ActiveText);
        label.Margin = new Thickness(16, 6);
        stack.Children.Add(label);
        stack.Children.Add(new Border { Height = 2 }
            .WithBinding(Border.BackgroundProperty, activePath, converter: Conv.TabUnderline));
        Ui.Clickable(stack, () => Execute(vm => vm.SelectBottomTabCommand.Execute(index)));
        return stack;
    }

    private TextBlock MetricLink(string text, SpanCostMetric metric, string activePath, Palette p)
    {
        return Ui.Link(text, () => Execute(vm => vm.SelectMetricCommand.Execute(metric)), p.OnSurfaceVariant, Type.LabelSm)
            .WithBinding(TextBlock.ForegroundProperty, activePath, converter: Conv.ActiveText);
    }

    private static GridLength[] RollupColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(130), Metrics.Px(110), Metrics.Px(110)];

    private static GridLength[] TopColumns() => [Metrics.Star, Metrics.Px(120), Metrics.Px(110), Metrics.Px(110)];

    private static Grid BuildRollupColumns(Palette p)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(RollupColumns()) };
        grid.Put(ColumnHeaderLabel("Span name", TextAlignment.Left, p), 0, 0);
        grid.Put(ColumnHeaderLabel("Count", TextAlignment.Right, p), 1, 0);
        grid.Put(ColumnHeaderLabel("Total duration ↓", TextAlignment.Right, p, p.Primary), 2, 0);
        grid.Put(ColumnHeaderLabel("Total CPU", TextAlignment.Right, p), 3, 0);
        grid.Put(ColumnHeaderLabel("Allocated", TextAlignment.Right, p), 4, 0);
        return grid;
    }

    private static Grid BuildTopColumns(Palette p)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(TopColumns()) };
        grid.Put(ColumnHeaderLabel("Span name", TextAlignment.Left, p), 0, 0);
        grid.Put(BoundColumnHeader(nameof(RunExplorerViewModel.TopDurationHeader), nameof(RunExplorerViewModel.IsDurationMetric), p), 1, 0);
        grid.Put(BoundColumnHeader(nameof(RunExplorerViewModel.TopCpuHeader), nameof(RunExplorerViewModel.IsCpuMetric), p), 2, 0);
        grid.Put(BoundColumnHeader(nameof(RunExplorerViewModel.TopAllocatedHeader), nameof(RunExplorerViewModel.IsAllocatedMetric), p), 3, 0);
        return grid;
    }

    private static TextBlock ColumnHeaderLabel(string text, TextAlignment alignment, Palette p, Color? color = null)
    {
        var label = Ui.Label(text, Type.LabelSm, color ?? p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        label.Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
        return label;
    }

    private static TextBlock BoundColumnHeader(string textPath, string activePath, Palette p)
    {
        var label = Ui.BoundLabel(textPath, Type.LabelSm, p.OnSurfaceVariant)
            .WithBinding(TextBlock.ForegroundProperty, activePath, converter: Conv.ActiveText);
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(0, 0, 12, 0);
        return label;
    }

    private static ListBox BuildList<T>(Func<T, Control> buildRow)
        where T : class
    {
        return new ListBox
        {
            SelectionMode = SelectionMode.Single,
            AutoScrollToSelectedItem = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            ItemContainerTheme = Ui.RowItemTheme,
            ItemTemplate = new FuncDataTemplate<T>((vm, _) => vm is null ? null : buildRow(vm)),
        };
    }

    private static Grid BuildRollupRow(RollupRowViewModel vm)
    {
        var p = Palette.Current;
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(RollupColumns()),
            Height = vm.RowHeight,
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
            var selected = vm.IsSelected;
            var primary = selected ? p.OnPrimaryContainer : p.OnSurface;
            grid.Background = Ui.Brush(selected ? p.PrimaryContainer : Colors.Transparent);
            name.Text = vm.Name;
            name.Foreground = Ui.Brush(primary);
            count.Text = vm.CountText;
            count.Foreground = Ui.Brush(primary);
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(vm.DurationIsOpen ? p.Warning : primary);
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(selected ? p.OnPrimaryContainer : p.OnSurfaceVariant);
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(selected ? p.OnPrimaryContainer : p.OnSurfaceVariant);
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => Execute(vm.SelectCommand), handCursor: false);
        return grid;
    }

    private static Grid BuildTopRow(TopConsumerRowViewModel vm)
    {
        var p = Palette.Current;
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(TopColumns()),
            Height = vm.RowHeight,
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
            var selected = vm.IsSelected;
            var primary = selected ? p.OnPrimaryContainer : p.OnSurface;
            grid.Background = Ui.Brush(selected ? p.PrimaryContainer : Colors.Transparent);
            name.Text = vm.Name;
            name.Foreground = Ui.Brush(primary);
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(primary);
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(selected ? p.OnPrimaryContainer : p.OnSurfaceVariant);
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(selected ? p.OnPrimaryContainer : p.OnSurfaceVariant);
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => Execute(vm.SelectCommand), handCursor: false);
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

    private Grid BuildInspector(Palette p)
    {
        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Span detail", Type.HeadlineSm, p.OnSurface), 0, 0);
        var hint = Ui.Link("Ctrl+I", () => Execute(vm => vm.ToggleInspectorCommand.Execute(null)), p.OnSurfaceVariant, Type.MonoSm);
        hint.HorizontalAlignment = HorizontalAlignment.Right;
        header.Put(hint, 1, 0);

        var body = new StackPanel { Spacing = 16, Margin = new Thickness(12) };
        body.Children.Add(Ui.Label("Select a span in the timeline or a table to inspect it.", Type.BodySm, p.OnSurfaceVariant, wrap: true)
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasNoSelectedSpan)));

        var detail = new StackPanel { Spacing = 16 }
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasSelectedSpan));

        var titleGrid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto), ColumnSpacing = 4 };
        titleGrid.Put(Ui.BoundLabel(nameof(RunExplorerViewModel.InspectorSpanName), Type.HeadlineMd, p.OnSurface, wrap: true), 0, 0);
        var copyName = Ui.Icon(Icons.ContentCopy, 14, p.OnSurfaceVariant);
        ToolTip.SetTip(copyName, "Copy span name");
        Ui.Clickable(copyName, () => Execute(vm => vm.CopySpanNameCommand.Execute(null)));
        titleGrid.Put(copyName, 1, 0);
        detail.Children.Add(titleGrid);

        detail.Children.Add(Ui.BoundLabel(nameof(RunExplorerViewModel.InspectorSubtitle), Type.MonoSm, p.OnSurfaceVariant));
        detail.Children.Add(Ui.Hairline(p.OutlineVariant));

        var fields = new StackPanel { Spacing = 8 };
        Field(fields, "Relative start", ValueLabel(nameof(RunExplorerViewModel.InspectorRelativeStartText), p), p);
        Field(
            fields,
            "Duration",
            ValueLabel(nameof(RunExplorerViewModel.InspectorDurationText), p)
                .WithBinding(TextBlock.ForegroundProperty, nameof(RunExplorerViewModel.InspectorIsOpen), converter: Conv.OpenValueText),
            p);
        Field(fields, "CPU time", ValueLabel(nameof(RunExplorerViewModel.InspectorCpuText), p), p);
        Field(fields, "Allocated", ValueLabel(nameof(RunExplorerViewModel.InspectorAllocatedText), p), p);

        var parentLink = Ui.Link(string.Empty, () => Execute(vm => vm.SelectParentCommand.Execute(null)), p.Primary, Type.MonoSm, underline: true)
            .WithBinding(TextBlock.TextProperty, nameof(RunExplorerViewModel.ParentLabel))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasParent));
        parentLink.HorizontalAlignment = HorizontalAlignment.Right;
        var noParent = Ui.Label("—", Type.MonoMd, p.OnSurfaceVariant)
            .WithBinding(Visual.IsVisibleProperty, nameof(RunExplorerViewModel.HasNoParent));
        noParent.TextAlignment = TextAlignment.Right;
        var parentCell = new Grid();
        parentCell.Children.Add(parentLink);
        parentCell.Children.Add(noParent);
        Field(fields, "Parent", parentCell, p);
        Field(fields, "Children", ValueLabel(nameof(RunExplorerViewModel.InspectorChildrenText), p), p);
        detail.Children.Add(fields);

        detail.Children.Add(Ui.Hairline(p.OutlineVariant));

        var raw = new StackPanel { Spacing = 4 };
        raw.Children.Add(Ui.Label("Raw capture ticks & IDs", Type.LabelSm, p.OnSurfaceVariant));
        raw.Children.Add(RawLine(nameof(RunExplorerViewModel.TraceIdLine), nameof(RunExplorerViewModel.HasTraceId), vm => vm.CopyTraceIdCommand.Execute(null), p));
        raw.Children.Add(RawLine(nameof(RunExplorerViewModel.SpanIdLine), nameof(RunExplorerViewModel.HasSpanId), vm => vm.CopySpanIdCommand.Execute(null), p));
        raw.Children.Add(RawLine(nameof(RunExplorerViewModel.DurationTicksLine), null, null, p));
        raw.Children.Add(RawLine(nameof(RunExplorerViewModel.AllocatedBytesLine), null, null, p));
        raw.Children.Add(RawLine(nameof(RunExplorerViewModel.CpuTicksLine), null, null, p));
        detail.Children.Add(raw);

        detail.Children.Add(
            Ui.BoundSecondaryButton(nameof(RunExplorerViewModel.SubtreeButtonText), p, Icons.AccountTree)
                .WithBinding(Button.CommandProperty, nameof(RunExplorerViewModel.ToggleSubtreeCommand)));

        body.Children.Add(detail);

        var grid = new Grid { RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star), Background = Ui.Brush(p.SurfaceContainerLow) };
        var headerBox = new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, p.OutlineVariant), 0, 0);
        grid.Put(new ScrollViewer { Content = body }, 0, 1);
        return grid;
    }

    private static void Field(StackPanel fields, string label, Control value, Palette p)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        grid.Put(Ui.Label(label, Type.LabelSm, p.OnSurfaceVariant), 0, 0);
        grid.Put(value, 1, 0);
        fields.Children.Add(grid);
    }

    private static TextBlock ValueLabel(string path, Palette p)
    {
        var label = Ui.BoundLabel(path, Type.MonoMd, p.OnSurface);
        label.TextAlignment = TextAlignment.Right;
        return label;
    }

    private Grid RawLine(string textPath, string? copyVisibilityPath, Action<RunExplorerViewModel>? copy, Palette p)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto), ColumnSpacing = 4 };
        grid.Put(Ui.BoundLabel(textPath, Type.MonoSm, p.OnSurfaceVariant), 0, 0);
        if (copyVisibilityPath is not null && copy is not null)
        {
            var icon = Ui.Icon(Icons.ContentCopy, 14, p.OnSurfaceVariant)
                .WithBinding(Visual.IsVisibleProperty, copyVisibilityPath);
            ToolTip.SetTip(icon, "Copy to clipboard");
            Ui.Clickable(icon, () => Execute(copy));
            grid.Put(icon, 1, 0);
        }

        return grid;
    }

    private void Execute(Action<RunExplorerViewModel> action)
    {
        if (DataContext is RunExplorerViewModel vm)
        {
            action(vm);
        }
    }

    private static void Execute(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
