using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

/// <summary>Open / Start screen: dropzone, recent snapshots, and shortcut hints.</summary>
public sealed class StartView : UserControl
{
    private readonly MainPage _host;
    private readonly Palette _p;
    private readonly ViewerSettings _settings;

    public StartView(MainPage host, Palette palette, ViewerSettings settings)
    {
        _host = host;
        _p = palette;
        _settings = settings;
        Content = Build();
    }

    private Grid Build()
    {
        var root = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.StarOf(5), Metrics.Px(1), Metrics.StarOf(7)),
            Background = Ui.Brush(_p.Surface),
        };
        root.Put(BuildLeft(), 0, 0);
        root.Put(Ui.VHairline(_p.OutlineVariant), 1, 0);
        root.Put(BuildRight(), 2, 0);
        return root;
    }

    private Border BuildLeft()
    {
        var left = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Star, Metrics.Auto),
        };

        var content = new StackPanel { Spacing = 16 };
        content.Children.Add(Ui.Label("Open snapshot", Type.HeadlineLg, _p.OnSurface));
        content.Children.Add(Ui.Label(
            "Inspect CPU time, allocations, and wall-clock latency from a SpanBlame JSON capture (version 1), or diff two runs by span identity.",
            Type.BodyMd,
            _p.OnSurfaceVariant,
            wrap: true));

        // Dropzone
        var dropStack = new StackPanel { Spacing = 12 };
        var dropHeading = new Grid { ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star), ColumnSpacing = 8 };
        dropHeading.Put(Ui.Icon(Icons.UploadFile, 20, _p.Primary), 0, 0);
        dropHeading.Put(Ui.Label("Drop one snapshot to inspect, or two to compare", Type.HeadlineSm, _p.OnSurface, wrap: true), 1, 0);
        dropStack.Children.Add(dropHeading);
        dropStack.Children.Add(Ui.Label("Supports SpanBlame JSON (version 1). All data stays local.", Type.BodySm, _p.OnSurfaceVariant, wrap: true));
        dropStack.Children.Add(Ui.Label("Reads local .json files directly from disk. Never attaches to processes or opens network sockets.", Type.BodySm, _p.OnSurfaceVariant, wrap: true));
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(Ui.PrimaryButton("Open file…", () => _ = _host.OpenFilePickerAsync(), _p, Icons.FolderOpen));
        actions.Children.Add(Ui.SecondaryButton("Pick two to diff…", () => _ = _host.OpenComparePickerAsync(), _p, Icons.CompareArrows));
        dropStack.Children.Add(actions);

        var dropzone = Ui.DashedBox(dropStack, _p.SurfaceContainerLowest, _p.Outline, new Thickness(16));
        DropTarget.Attach(dropzone, paths => _ = _host.OpenPathsAsync(paths));
        content.Children.Add(dropzone);

        var explainer = new StackPanel { Spacing = 4, Margin = new Thickness(0, 8, 0, 0) };
        explainer.Children.Add(Ui.Label("What is a snapshot?", Type.LabelMd, _p.OnSurfaceVariant));
        explainer.Children.Add(Ui.Label(
            "A snapshot is a version 1 SpanBlame JSON ledger written by an instrumented .NET process. It lists Activity spans with attributed CPU time, allocated bytes, and wall-clock duration. Timestamps are Stopwatch ticks relative to the run — read-only and offline.",
            Type.BodySm,
            _p.OnSurfaceVariant,
            wrap: true));
        content.Children.Add(explainer);

        left.Put(content, 0, 0);

        // Shortcuts footer
        var footer = new StackPanel { Spacing = 8 };
        footer.Children.Add(Ui.Hairline(_p.OutlineVariant));
        footer.Children.Add(Ui.Label("Shortcuts", Type.LabelSm, _p.OnSurfaceVariant));
        var shortcuts = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Star),
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Auto),
            RowSpacing = 4,
        };
        shortcuts.Put(Ui.Label("Ctrl+O · Open snapshot", Type.MonoSm, _p.OnSurfaceVariant), 0, 0);
        shortcuts.Put(Ui.Label("Ctrl+Shift+O · Compare", Type.MonoSm, _p.OnSurfaceVariant), 1, 0);
        shortcuts.Put(Ui.Label("Ctrl+Tab · Switch tab", Type.MonoSm, _p.OnSurfaceVariant), 0, 1);
        shortcuts.Put(Ui.Label("Ctrl+, · Settings", Type.MonoSm, _p.OnSurfaceVariant), 1, 1);
        footer.Children.Add(shortcuts);
        left.Put(footer, 0, 1);

        return new Border { Background = Ui.Brush(_p.SurfaceContainerLow), Padding = new Thickness(24), Child = left };
    }

    private Border BuildRight()
    {
        var right = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Auto, Metrics.Star),
        };

        var recent = _host.RecentFiles;
        var header = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 8,
        };
        header.Put(Ui.Label("Recent snapshots", Type.HeadlineMd, _p.OnSurface), 0, 0);
        header.Put(Ui.Label($"{recent.Count} files", Type.MonoSm, _p.OnSurfaceVariant), 1, 0);
        if (recent.Count > 0 && !_host.ConfirmingClearHistory)
        {
            var clear = Ui.Link("Clear history", _host.BeginClearHistory, _p.OnSurfaceVariant, Type.LabelSm);
            clear.HorizontalAlignment = HorizontalAlignment.Right;
            header.Put(clear, 3, 0);
        }

        right.Put(Ui.WithBottomHairline(header, _p.OutlineVariant), 0, 0);

        var body = new StackPanel { Spacing = 12, Margin = new Thickness(0, 12, 0, 0) };
        if (_host.ConfirmingClearHistory)
        {
            body.Children.Add(Ui.ConfirmPanel(
                $"Remove all {recent.Count} entries from recent snapshots? Files on disk will not be deleted.",
                "Clear history",
                _host.ClearRecentFiles,
                _host.CancelClearHistory,
                _p));
        }

        if (recent.Count == 0)
        {
            body.Children.Add(Ui.Label("No recent snapshots. Open a snapshot to see it here.", Type.BodySm, _p.OnSurfaceVariant, wrap: true));
        }
        else
        {
            body.Children.Add(BuildRecentTable(recent));
        }

        var scroll = new ScrollViewer
        {
            Content = body,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        right.Put(scroll, 0, 1);
        return new Border { Background = Ui.Brush(_p.Surface), Padding = new Thickness(24), Child = right };
    }

    private StackPanel BuildRecentTable(IReadOnlyList<RecentFile> recent)
    {
        var container = new StackPanel { Spacing = 0 };
        container.Children.Add(Ui.Box(BuildRecentHeader(), _p.SurfaceContainer, _p.OutlineVariant, 0));

        var rows = new StackPanel { Spacing = 0 };
        foreach (var entry in recent)
        {
            rows.Children.Add(BuildRecentRow(entry));
        }

        container.Children.Add(Ui.Box(rows, _p.SurfaceContainerLowest, _p.OutlineVariant, 0));
        return container;
    }

    private static GridLength[] RecentColumns() => [Metrics.Star, Metrics.Px(90), Metrics.Px(110), Metrics.Px(140), Metrics.Px(130)];

    private Border BuildRecentHeader()
    {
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

    private Grid BuildRecentRow(RecentFile entry)
    {
        var missing = !File.Exists(entry.Path);
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(RecentColumns()),
        };

        var nameStack = new StackPanel { Spacing = 2, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Ui.Label(entry.FileName, Type.MonoMd, missing ? _p.OnSurfaceVariant : _p.OnSurface);
        if (missing)
        {
            name.TextDecorations = TextDecorations.Strikethrough;
        }

        nameStack.Children.Add(name);
        nameStack.Children.Add(missing
            ? Ui.Label("File not found on disk", Type.BodySm, _p.Error)
            : Ui.Label(entry.Folder, Type.BodySm, _p.OnSurfaceVariant));
        grid.Put(nameStack, 0, 0);

        grid.Put(NumberCell(missing ? "—" : ValueFormatter.FormatCount(entry.SpanCount), missing ? _p.OnSurfaceVariant : _p.OnSurface), 1, 0);
        grid.Put(NumberCell(missing ? "—" : ValueFormatter.FormatDuration(entry.Duration, _settings.Duration), missing ? _p.OnSurfaceVariant : _p.OnSurface), 2, 0);

        var captured = Ui.Label(ValueFormatter.FormatCaptured(entry.CapturedAt, DateTimeOffset.Now), Type.BodySm, _p.OnSurfaceVariant);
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
        if (missing)
        {
            actions.Children.Add(Ui.Link("Remove", () => _host.RemoveRecent(entry.Path), _p.OnSurfaceVariant, Type.LabelSm));
        }
        else
        {
            actions.Children.Add(Ui.Link("Open", () => _ = _host.OpenPathsAsync(new[] { entry.Path }), _p.Primary, Type.LabelSm));
            actions.Children.Add(Ui.Link("Diff", () => _ = _host.OpenRecentForCompareAsync(entry.Path), _p.OnSurfaceVariant, Type.LabelSm));
        }

        grid.Put(actions, 4, 0);

        return Ui.WithBottomHairline(new Border { Padding = new Thickness(0, 8), Child = grid }, _p.OutlineVariant);
    }

    private static TextBlock NumberCell(string text, Color color)
    {
        var label = Ui.Label(text, Type.MonoMd, color);
        label.TextAlignment = TextAlignment.Right;
        label.Margin = new Thickness(0, 0, 12, 0);
        return label;
    }
}
