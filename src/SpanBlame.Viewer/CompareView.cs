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

/// <summary>Compare view: baseline/current pickers, identity key selector, sorted diff table, diff inspector.</summary>
public sealed class CompareView : UserControl
{
    private CompareViewModel? _vm;
    private bool _subscribed;
    private ListBox _table = null!;

    public CompareView()
    {
        var p = Palette.Current;
        var root = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Px(1), Metrics.Star),
            Background = Ui.Brush(p.SurfaceContainerLowest),
        };
        root.Put(BuildHeader(p), 0, 0);
        root.Put(Ui.Hairline(p.OutlineVariant), 0, 1);
        root.Put(BuildBody(p), 0, 2);
        Content = root;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        Detach();
        _vm = DataContext as CompareViewModel;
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
        _vm.SelectionMoved += OnSelectionMoved;
    }

    private void Detach()
    {
        if (_vm is null || !_subscribed)
        {
            return;
        }

        _subscribed = false;
        _vm.SelectionMoved -= OnSelectionMoved;
    }

    private void OnSelectionMoved()
    {
        if (_vm?.SelectedRow is { } row)
        {
            _table.ScrollIntoView(row);
        }
    }

    private static Border BuildHeader(Palette p)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 12,
        };

        var pickers = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };

        var baselinePicker = Ui.Picker(p, 190)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(CompareViewModel.DocumentLabels))
            .WithBinding(SelectingItemsControl.SelectedIndexProperty, nameof(CompareViewModel.BaselineIndex), BindingMode.TwoWay);
        var baselineBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        baselineBox.Children.Add(Ui.Label("Baseline:", Type.LabelSm, p.OnSurfaceVariant));
        baselineBox.Children.Add(baselinePicker);
        pickers.Children.Add(Ui.PickerBox(baselineBox, p.SurfaceContainerLowest, p.OutlineVariant));

        var swap = Ui.IconButton(Icons.SwapHoriz, "Swap baseline and current", p.OnSurface, p.SurfaceContainerLowest)
            .WithBinding(Button.CommandProperty, nameof(CompareViewModel.SwapCommand));
        swap.BorderBrush = Ui.Brush(p.OutlineVariant);
        swap.BorderThickness = new Thickness(1);
        pickers.Children.Add(swap);

        var currentPicker = Ui.Picker(p, 190)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(CompareViewModel.DocumentLabels))
            .WithBinding(SelectingItemsControl.SelectedIndexProperty, nameof(CompareViewModel.CurrentIndex), BindingMode.TwoWay);
        var currentBox = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        currentBox.Children.Add(Ui.Label("Current:", Type.LabelSm, p.OnSurfaceVariant));
        currentBox.Children.Add(currentPicker);
        pickers.Children.Add(Ui.PickerBox(currentBox, p.SurfaceContainerLowest, p.OutlineVariant));

        grid.Put(pickers, 0, 0);

        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        right.Children.Add(Ui.Label("↑/↓ select · Enter inspect", Type.MonoSm, p.OnSurfaceVariant));

        var identityStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        var identityRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
        identityRow.Children.Add(Ui.Label("Identity key:", Type.LabelSm, p.OnSurfaceVariant));
        var identityPicker = Ui.Picker(p, 170)
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(CompareViewModel.IdentityLabels))
            .WithBinding(SelectingItemsControl.SelectedIndexProperty, nameof(CompareViewModel.IdentityIndex), BindingMode.TwoWay);
        identityRow.Children.Add(identityPicker);
        identityStack.Children.Add(identityRow);
        identityStack.Children.Add(Ui.BoundLabel(nameof(CompareViewModel.ExampleText), Type.MonoSm, p.OnSurfaceVariant));
        right.Children.Add(identityStack);

        grid.Put(right, 2, 0);
        return new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(12, 8), Child = grid };
    }

    private Grid BuildBody(Palette p)
    {
        var body = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            Background = Ui.Brush(p.SurfaceContainerLowest),
        };

        var tableHost = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
            Background = Ui.Brush(p.SurfaceContainerLowest),
        };

        var headerHost = new Border
        {
            Background = Ui.Brush(p.SurfaceContainer),
            Child = BuildTableHeader(p),
        }.WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.IsTableVisible));
        tableHost.Put(Ui.WithBottomHairline(headerHost, p.OutlineVariant), 0, 0);

        _table = new ListBox
        {
            SelectionMode = SelectionMode.Single,
            AutoScrollToSelectedItem = false,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            ItemContainerTheme = Ui.RowItemTheme,
            ItemTemplate = new FuncDataTemplate<DiffRowViewModel>((vm, _) => vm is null ? null : BuildDiffRow(vm)),
        };
        _table
            .WithBinding(ItemsControl.ItemsSourceProperty, nameof(CompareViewModel.RowItems))
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.IsTableVisible));
        tableHost.Put(_table, 0, 1);

        tableHost.Put(BuildEmptySlots(p).WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.IsEmptySlotsVisible)), 0, 1);
        tableHost.Put(
            Ui.BoundLabel(nameof(CompareViewModel.MessageText), Type.BodySm, p.OnSurfaceVariant)
                .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.IsMessageVisible)),
            0,
            1);
        body.Put(tableHost, 0, 0);

        var inspectorColumn = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Px(1), Metrics.Px(Metrics.DiffInspectorWidth)),
        }.WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.InspectorVisible));
        inspectorColumn.Put(Ui.VHairline(p.OutlineVariant), 0, 0);
        inspectorColumn.Put(BuildInspector(p), 1, 0);
        body.Put(inspectorColumn, 1, 0);

        return body;
    }

    private static GridLength[] DiffColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(120), Metrics.Px(100), Metrics.Px(120)];

    private static StackPanel BuildEmptySlots(Palette p)
    {
        var panel = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        panel.Children.Add(Ui.Icon(Icons.CompareArrows, 24, p.OnSurfaceVariant));
        panel.Children.Add(Ui.Label("Pick a baseline and a current snapshot to compare.", Type.HeadlineSm, p.OnSurface));
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center };
        buttons.Children.Add(Ui.PrimaryButton("Choose baseline…", p).WithBinding(Button.CommandProperty, nameof(CompareViewModel.ChooseBaselineCommand)));
        buttons.Children.Add(Ui.SecondaryButton("Choose current…", p).WithBinding(Button.CommandProperty, nameof(CompareViewModel.ChooseCurrentCommand)));
        panel.Children.Add(buttons);
        return panel;
    }

    private static Border BuildTableHeader(Palette p)
    {
        var grid = new Grid { ColumnDefinitions = Ui.Columns(DiffColumns()) };
        grid.Put(SortHeader(nameof(CompareViewModel.IdentityHeaderText), nameof(CompareViewModel.IsIdentitySortActive), DiffSortColumn.Identity, TextAlignment.Left, p), 0, 0);
        grid.Put(SortHeader(nameof(CompareViewModel.CountHeaderText), nameof(CompareViewModel.IsCountSortActive), DiffSortColumn.CountDelta, TextAlignment.Right, p), 1, 0);
        grid.Put(SortHeader(nameof(CompareViewModel.DurationHeaderText), nameof(CompareViewModel.IsDurationSortActive), DiffSortColumn.DurationDelta, TextAlignment.Right, p), 2, 0);
        grid.Put(SortHeader(nameof(CompareViewModel.CpuHeaderText), nameof(CompareViewModel.IsCpuSortActive), DiffSortColumn.CpuTimeDelta, TextAlignment.Right, p), 3, 0);
        grid.Put(SortHeader(nameof(CompareViewModel.AllocatedHeaderText), nameof(CompareViewModel.IsAllocatedSortActive), DiffSortColumn.AllocatedBytesDelta, TextAlignment.Right, p), 4, 0);
        return new Border { Padding = new Thickness(0, 6), Child = grid };
    }

    private static TextBlock SortHeader(string textPath, string activePath, DiffSortColumn column, TextAlignment alignment, Palette p)
    {
        var label = Ui.BoundLabel(textPath, Type.LabelSm, p.OnSurfaceVariant)
            .WithBinding(TextBlock.ForegroundProperty, activePath, converter: Conv.ActiveText);
        label.TextAlignment = alignment;
        label.Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
        Ui.Clickable(label, () =>
        {
            if (label.DataContext is CompareViewModel vm && vm.SortCommand.CanExecute(column))
            {
                vm.SortCommand.Execute(column);
            }
        });
        return label;
    }

    private static Grid BuildDiffRow(DiffRowViewModel vm)
    {
        var p = Palette.Current;
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(DiffColumns()),
            Height = vm.RowHeight,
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
            var selected = vm.IsSelected;
            grid.Background = Ui.Brush(selected ? p.PrimaryContainer : Colors.Transparent);
            identity.Text = vm.Identity;
            identity.Foreground = Ui.Brush(selected ? p.OnPrimaryContainer : p.OnSurface);
            badge.IsVisible = vm.HasBadge;
            badge.Background = Ui.Brush(vm.Status == DiffRowStatus.CurrentOnly ? p.RegressionContainer : p.SurfaceContainerHigh);
            badgeLabel.Text = vm.BadgeText;
            badgeLabel.Foreground = Ui.Brush(vm.Status == DiffRowStatus.CurrentOnly ? p.OnRegressionContainer : p.OnSurfaceVariant);
            count.Text = vm.CountText;
            count.Foreground = Ui.Brush(DeltaColor(vm.CountDirection, p));
            duration.Text = vm.DurationText;
            duration.Foreground = Ui.Brush(DeltaColor(vm.DurationDirection, p));
            cpu.Text = vm.CpuText;
            cpu.Foreground = Ui.Brush(DeltaColor(vm.CpuDirection, p));
            allocated.Text = vm.AllocatedText;
            allocated.Foreground = Ui.Brush(DeltaColor(vm.AllocatedDirection, p));
        }

        Apply();
        vm.PropertyChanged += (_, _) => Apply();
        Ui.Clickable(grid, () => Execute(vm.SelectCommand), handCursor: false);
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

    private static Color DeltaColor(DeltaDirection direction, Palette p) => direction switch
    {
        DeltaDirection.Regression => p.Regression,
        DeltaDirection.Improvement => p.Improvement,
        _ => p.OnSurfaceVariant,
    };

    private static void Execute(ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }

    private static Grid BuildInspector(Palette p)
    {
        var header = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto) };
        header.Put(Ui.Label("Diff entry", Type.HeadlineSm, p.OnSurface), 0, 0);

        var badgeLabel = Ui.BoundLabel(nameof(CompareViewModel.BadgeText), Type.LabelSm, p.OnSurfaceVariant)
            .WithBinding(TextBlock.ForegroundProperty, nameof(CompareViewModel.InspectorBadgeKind), converter: Conv.BadgeForeground);
        var badge = Ui.Box(badgeLabel, p.SurfaceContainerHigh, null, Metrics.RadiusXs, new Thickness(6, 2))
            .WithBinding(Border.BackgroundProperty, nameof(CompareViewModel.InspectorBadgeKind), converter: Conv.BadgeBackground)
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.HasSelectedRow));
        badge.VerticalAlignment = VerticalAlignment.Center;
        header.Put(badge, 1, 0);

        var body = new StackPanel { Spacing = 16, Margin = new Thickness(12) };
        body.Children.Add(Ui.Label("Select a diff entry to inspect it.", Type.BodySm, p.OnSurfaceVariant, wrap: true)
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.HasNoSelectedRow)));

        var detail = new StackPanel { Spacing = 16 }
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.HasSelectedRow));
        detail.Children.Add(Ui.BoundLabel(nameof(CompareViewModel.InspectorIdentity), Type.MonoLg, p.OnSurface, wrap: true));
        detail.Children.Add(Ui.BoundLabel(nameof(CompareViewModel.InspectorSubtitle), Type.BodySm, p.OnSurfaceVariant));
        detail.Children.Add(Ui.Hairline(p.OutlineVariant));
        detail.Children.Add(BuildMetrics(p));

        var currentButton = Ui.PrimaryButton("Filter Current Explorer to spans", p, Icons.FilterAlt)
            .WithBinding(Button.CommandProperty, nameof(CompareViewModel.FilterCurrentCommand))
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.HasCurrentDocument));
        currentButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        detail.Children.Add(currentButton);

        var baselineButton = Ui.SecondaryButton("Filter Baseline Explorer to spans", p)
            .WithBinding(Button.CommandProperty, nameof(CompareViewModel.FilterBaselineCommand))
            .WithBinding(Visual.IsVisibleProperty, nameof(CompareViewModel.HasBaselineDocument));
        baselineButton.HorizontalAlignment = HorizontalAlignment.Stretch;
        detail.Children.Add(baselineButton);

        body.Children.Add(detail);

        var grid = new Grid { RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star), Background = Ui.Brush(p.SurfaceContainerLow) };
        var headerBox = new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(12, 0), Height = Metrics.PaneHeaderHeight, Child = header };
        grid.Put(Ui.WithBottomHairline(headerBox, p.OutlineVariant), 0, 0);
        grid.Put(new ScrollViewer { Content = body }, 0, 1);
        return grid;
    }

    private static Grid BuildMetrics(Palette p)
    {
        var metrics = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Px(78), Metrics.Px(78), Metrics.Px(112)),
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Auto, Metrics.Auto, Metrics.Auto, Metrics.Auto),
            RowSpacing = 4,
        };
        metrics.Put(MetricHeader("Metric", TextAlignment.Left, p), 0, 0);
        metrics.Put(MetricHeader("Baseline", TextAlignment.Right, p), 1, 0);
        metrics.Put(MetricHeader("Current", TextAlignment.Right, p), 2, 0);
        metrics.Put(MetricHeader("Delta", TextAlignment.Right, p), 3, 0);

        MetricRow(metrics, 1, "Count", nameof(CompareViewModel.CountMetric), p);
        MetricRow(metrics, 2, "Duration", nameof(CompareViewModel.DurationMetric), p);
        MetricRow(metrics, 3, "CPU time", nameof(CompareViewModel.CpuMetric), p);
        MetricRow(metrics, 4, "Allocated", nameof(CompareViewModel.AllocatedMetric), p);
        return metrics;
    }

    private static TextBlock MetricHeader(string text, TextAlignment alignment, Palette p)
    {
        var label = Ui.Label(text, Type.LabelSm, p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        return label;
    }

    private static void MetricRow(Grid metrics, int row, string label, string metricPath, Palette p)
    {
        metrics.Put(Ui.Label(label, Type.BodySm, p.OnSurface), 0, row);
        metrics.Put(MetricValue($"{metricPath}.BaselineText", p), 1, row);
        metrics.Put(MetricValue($"{metricPath}.CurrentText", p), 2, row);
        var delta = MetricValue($"{metricPath}.DeltaText", p)
            .WithBinding(TextBlock.ForegroundProperty, $"{metricPath}.Direction", converter: Conv.DeltaText);
        metrics.Put(delta, 3, row);
    }

    private static TextBlock MetricValue(string path, Palette p)
    {
        var label = Ui.BoundLabel(path, Type.MonoSm, p.OnSurface);
        label.TextAlignment = TextAlignment.Right;
        return label;
    }
}
