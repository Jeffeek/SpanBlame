using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Open / Start screen: dropzone, recent snapshots, and shortcut hints.</summary>
public sealed class StartView : UserControl
{
    private readonly Palette _p;

    public StartView()
    {
        _p = Palette.Current;
        Content = Build();
    }

    private Grid Build()
    {
        var p = _p;
        var root = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.StarOf(5), Metrics.Px(1), Metrics.StarOf(7)),
            Background = Ui.Brush(p.Surface),
        };
        root.Put(BuildLeft(), 0, 0);
        root.Put(Ui.VHairline(p.OutlineVariant), 1, 0);
        root.Put(BuildRight(), 2, 0);
        return root;
    }

    private Border BuildLeft()
    {
        var p = _p;
        var left = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Star, Metrics.Auto),
        };

        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(Ui.Label("Open snapshot", Type.HeadlineLg, p.OnSurface));
        content.Children.Add(Ui.Label(
            "Inspect CPU time, allocations, and wall-clock latency from a SpanBlame JSON capture (version 1), or diff two runs by span identity.",
            Type.BodyMd,
            p.OnSurfaceVariant,
            wrap: true));

        // Dropzone
        var dropStack = new StackPanel { Spacing = 12 };
        var dropHeading = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star), ColumnSpacing = 8 };
        dropHeading.Put(Ui.Icon(Icons.UploadFile, 20, p.Primary), 0, 0);
        dropHeading.Put(Ui.Label("Drop one snapshot to inspect, or two to compare", Type.HeadlineSm, p.OnSurface, wrap: true), 1, 0);
        dropStack.Children.Add(dropHeading);
        dropStack.Children.Add(Ui.Label("Supports SpanBlame JSON (version 1). All data stays local.", Type.BodySm, p.OnSurfaceVariant, wrap: true));
        dropStack.Children.Add(Ui.Label("Reads local .json files directly from disk. Never attaches to processes or opens network sockets.", Type.BodySm, p.OnSurfaceVariant, wrap: true));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(Ui.PrimaryButton("Open file…", p, Icons.FolderOpen).WithBinding(Button.CommandProperty, nameof(StartViewModel.OpenFileCommand)));
        actions.Children.Add(Ui.SecondaryButton("Pick two to diff…", p, Icons.CompareArrows).WithBinding(Button.CommandProperty, nameof(StartViewModel.OpenCompareCommand)));
        dropStack.Children.Add(actions);

        var dropzone = Ui.DashedBox(dropStack, p.SurfaceContainerLowest, p.Outline, new Thickness(16));
        DropTarget.Attach(dropzone, paths =>
        {
            if (dropzone.DataContext is StartViewModel vm)
            {
                _ = vm.OpenPathsAsync(paths);
            }
        });
        content.Children.Add(dropzone);

        var explainer = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        explainer.Children.Add(Ui.Label("What is a snapshot?", Type.LabelMd, p.OnSurfaceVariant));
        explainer.Children.Add(Ui.Label(
            "A snapshot is a version 1 SpanBlame JSON ledger written by an instrumented .NET process. It lists Activity spans with attributed CPU time, allocated bytes, and wall-clock duration. Timestamps are Stopwatch ticks relative to the run — read-only and offline.",
            Type.BodySm,
            p.OnSurfaceVariant,
            wrap: true));
        content.Children.Add(explainer);

        left.Put(content, 0, 0);

        // Shortcuts footer
        var footer = new StackPanel { Spacing = 8 };
        footer.Children.Add(Ui.Hairline(p.OutlineVariant));
        footer.Children.Add(Ui.Label("Shortcuts", Type.LabelSm, p.OnSurfaceVariant));
        var shortcuts = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Star),
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Auto),
            RowSpacing = 4,
        };
        shortcuts.Put(Ui.Label("Ctrl+O · Open snapshot", Type.MonoSm, p.OnSurfaceVariant), 0, 0);
        shortcuts.Put(Ui.Label("Ctrl+Shift+O · Compare", Type.MonoSm, p.OnSurfaceVariant), 1, 0);
        shortcuts.Put(Ui.Label("Ctrl+Tab · Switch tab", Type.MonoSm, p.OnSurfaceVariant), 0, 1);
        shortcuts.Put(Ui.Label("Ctrl+, · Settings", Type.MonoSm, p.OnSurfaceVariant), 1, 1);
        footer.Children.Add(shortcuts);
        left.Put(footer, 0, 1);

        return new Border { Background = Ui.Brush(p.SurfaceContainerLow), Padding = new Thickness(24), Child = left };
    }

    private Border BuildRight()
    {
        var p = _p;
        var right = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
        };

        var header = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 8,
        };
        header.Put(Ui.Label("Recent snapshots", Type.HeadlineMd, p.OnSurface), 0, 0);
        header.Put(Ui.BoundLabel(nameof(StartViewModel.RecentCountText), Type.MonoSm, p.OnSurfaceVariant), 1, 0);
        var clear = Ui.Link("Clear history", () => Execute(vm => vm.BeginClearHistoryCommand.Execute(null)), p.OnSurfaceVariant, Type.LabelSm);
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        clear.WithBinding(Visual.IsVisibleProperty, nameof(StartViewModel.ShowClearLink));
        header.Put(clear, 3, 0);

        right.Put(Ui.WithBottomHairline(header, p.OutlineVariant), 0, 0);

        var body = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0) };

        var confirmButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        confirmButtons.Children.Add(Ui.SecondaryButton("Cancel", p).WithBinding(Button.CommandProperty, nameof(StartViewModel.CancelClearHistoryCommand)));
        confirmButtons.Children.Add(Ui.DangerButton("Clear history", p).WithBinding(Button.CommandProperty, nameof(StartViewModel.ClearHistoryCommand)));
        var confirmStack = new StackPanel { Spacing = 8 };
        confirmStack.Children.Add(Ui.BoundLabel(nameof(StartViewModel.ConfirmMessage), Type.BodySm, p.OnErrorContainer, wrap: true));
        confirmStack.Children.Add(confirmButtons);
        body.Children.Add(Ui.Box(confirmStack, p.ErrorContainer, p.Error, 0, new Thickness(12, 12))
            .WithBinding(Visual.IsVisibleProperty, nameof(StartViewModel.ConfirmingClearHistory)));

        body.Children.Add(Ui.Label("No recent snapshots. Open a snapshot to see it here.", Type.BodySm, p.OnSurfaceVariant, wrap: true)
            .WithBinding(Visual.IsVisibleProperty, nameof(StartViewModel.IsRecentEmpty)));

        var table = new StackPanel { Spacing = 0 }.WithBinding(Visual.IsVisibleProperty, nameof(StartViewModel.HasRecentFiles));
        table.Children.Add(Ui.Box(BuildRecentHeader(), p.SurfaceContainer, p.OutlineVariant, 0));
        var rows = new ItemsControl
        {
            Padding = new Thickness(0),
            ItemTemplate = new FuncDataTemplate<RecentFileViewModel>((vm, _) => vm is null ? null : BuildRecentRow(vm)),
        };
        rows.WithBinding(ItemsControl.ItemsSourceProperty, nameof(StartViewModel.RecentFiles));
        table.Children.Add(Ui.Box(rows, p.SurfaceContainerLowest, p.OutlineVariant, 0));
        body.Children.Add(table);

        var scroll = new ScrollViewer
        {
            Content = body,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        right.Put(scroll, 0, 1);
        return new Border { Background = Ui.Brush(p.Surface), Padding = new Thickness(24), Child = right };
    }

    private static GridLength[] RecentColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(110), Metrics.Px(140), Metrics.Px(130)];

    private Border BuildRecentHeader()
    {
        var p = _p;
        var grid = new Grid { ColumnDefinitions = Ui.Columns(RecentColumns()) };
        grid.Put(HeaderCell("Snapshot", TextAlignment.Left), 0, 0);
        grid.Put(HeaderCell("Spans", TextAlignment.Right), 1, 0);
        grid.Put(HeaderCell("Duration", TextAlignment.Right), 2, 0);
        grid.Put(HeaderCell("Captured", TextAlignment.Right), 3, 0);
        grid.Put(HeaderCell("Actions", TextAlignment.Right), 4, 0);
        return new Border { Padding = new Thickness(0, 6), Child = grid };
    }

    private TextBlock HeaderCell(string text, TextAlignment alignment)
    {
        var label = Ui.Label(text, Type.LabelSm, _p.OnSurfaceVariant);
        label.TextAlignment = alignment;
        label.Margin = alignment == TextAlignment.Left ? new Thickness(12, 0, 0, 0) : new Thickness(0, 0, 12, 0);
        return label;
    }

    private Grid BuildRecentRow(RecentFileViewModel vm)
    {
        var p = _p;
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(RecentColumns()),
        };

        var nameStack = new StackPanel { Spacing = 2, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Label(vm.FileName, Type.MonoMd, vm.IsMissing ? p.OnSurfaceVariant : p.OnSurface);
        if (vm.IsMissing)
        {
            name.TextDecorations = TextDecorations.Strikethrough;
        }

        nameStack.Children.Add(name);
        nameStack.Children.Add(Ui.Label(vm.Subtitle, Type.BodySm, vm.IsMissing ? p.Error : p.OnSurfaceVariant));
        grid.Put(nameStack, 0, 0);

        grid.Put(NumberCell(vm.SpansText, vm.IsMissing ? p.OnSurfaceVariant : p.OnSurface), 1, 0);
        grid.Put(NumberCell(vm.DurationText, vm.IsMissing ? p.OnSurfaceVariant : p.OnSurface), 2, 0);

        var captured = Ui.Label(vm.CapturedText, Type.BodySm, p.OnSurfaceVariant);
        captured.TextAlignment = TextAlignment.Right;
        captured.Margin = new Thickness(0, 0, 12, 0);
        grid.Put(captured, 3, 0);

        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        if (vm.IsMissing)
        {
            actions.Children.Add(CommandLink("Remove", vm.RemoveCommand, p.OnSurfaceVariant));
        }
        else
        {
            actions.Children.Add(CommandLink("Open", vm.OpenCommand, p.Primary));
            actions.Children.Add(CommandLink("Diff", vm.DiffCommand, p.OnSurfaceVariant));
        }

        grid.Put(actions, 4, 0);

        return Ui.WithBottomHairline(new Border { Padding = new Thickness(0, 8), Child = grid }, p.OutlineVariant);
    }

    private static TextBlock CommandLink(string text, ICommand command, Color color)
    {
        return Ui.Link(text, () =>
        {
            if (command.CanExecute(null))
            {
                command.Execute(null);
            }
        }, color, Type.LabelSm);
    }

    private static TextBlock NumberCell(string text, Color color)
    {
        var label = Ui.Label(text, Type.MonoMd, color);
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(0, 0, 12, 0);
        return label;
    }

    private void Execute(Action<StartViewModel> action)
    {
        if (DataContext is StartViewModel vm)
        {
            action(vm);
        }
    }
}
