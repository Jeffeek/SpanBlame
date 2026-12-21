using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>
/// Custom-drawn span timeline: ruler, hierarchical rows, span bars, and scrollbar. Only the visible
/// rows are drawn, so large snapshots stay responsive. Interactions: click selects, drag pans time,
/// Shift+drag brushes a time range, wheel zooms at the cursor (Shift+wheel scrolls rows).
/// </summary>
public sealed class TimelineView : Control
{
    private const float _scrollbarWidth = 10;
    private const float _barHeight = 16;
    private const float _canvasLeft = (float)Metrics.TimelineGutterWidth;

    // Live palette brushes: each recolors on theme switch via its bound resource Color, so the
    // timeline repaints correctly without a manual rebuild. Built once to avoid per-frame allocation.
    private readonly IBrush _bgLowest = ThemeBrushes.Live("SurfaceContainerLowestBrush");
    private readonly IBrush _bgLow = ThemeBrushes.Live("SurfaceContainerLowBrush");
    private readonly IBrush _hairline = ThemeBrushes.Live("OutlineVariantBrush");
    private readonly IBrush _variant = ThemeBrushes.Live("OnSurfaceVariantBrush");
    private readonly IBrush _onSurface = ThemeBrushes.Live("OnSurfaceBrush");
    private readonly IBrush _primary = ThemeBrushes.Live("PrimaryBrush");
    private readonly IBrush _warning = ThemeBrushes.Live("WarningBrush");
    private readonly IBrush _primaryContainer = ThemeBrushes.Live("PrimaryContainerBrush");
    private readonly IBrush _onPrimaryContainer = ThemeBrushes.Live("OnPrimaryContainerBrush");
    private readonly IBrush _warningContainer = ThemeBrushes.Live("WarningContainerBrush");
    private readonly IBrush _onWarningContainer = ThemeBrushes.Live("OnWarningContainerBrush");
    private readonly IBrush _barFill = ThemeBrushes.Live("SurfaceContainerHighBrush");
    private readonly IBrush _barStroke = ThemeBrushes.Live("OutlineBrush");
    private readonly IBrush _track = ThemeBrushes.Live("SurfaceContainerBrush");
    private readonly IBrush _thumb = ThemeBrushes.Live("SurfaceContainerHighestBrush");

    private RunExplorerViewModel? _vm;
    private bool _subscribed;
    private double _scrollY;
    private DragMode _dragMode;
    private Point _dragStart;
    private float _dragLastX;
    private float _dragLastY;
    private TimeSpan _brushAnchor;
    private TimeRange? _pendingBrush;

    private enum DragMode
    {
        None,
        ClickOrPan,
        Pan,
        Brush,
        Scrollbar,
        Scroll,
    }

    public TimelineView()
    {
        ClipToBounds = true;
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

    public override void Render(DrawingContext context)
    {
        var vm = _vm;
        var width = (float)Bounds.Width;
        var height = (float)Bounds.Height;
        if (vm is null || width <= 0 || height <= 0)
        {
            return;
        }

        context.FillRectangle(_bgLowest, new Rect(0, 0, width, height));

        var canvasLeft = _canvasLeft;
        var canvasRight = Math.Max(canvasLeft + 1, width - _scrollbarWidth);
        var canvasWidth = canvasRight - canvasLeft;
        var rulerHeight = (float)Metrics.TimelineRulerHeight;
        var rows = vm.View.Rows;
        var rowHeight = (float)vm.Settings.RowHeight;
        var rowsHeight = height - rulerHeight;

        DrawRuler(context, vm, width, canvasLeft, canvasWidth, rulerHeight);

        if (rows.Count == 0)
        {
            DrawText(context, "No spans match the current filter.", Fonts.Sans, FontWeight.Normal, 12, _variant, canvasLeft, rulerHeight, canvasWidth, rowsHeight, TextAlignment.Center);
            return;
        }

        var totalHeight = rows.Count * rowHeight;
        var maxScroll = Math.Max(0, totalHeight - rowsHeight);
        _scrollY = Math.Clamp(_scrollY, 0, maxScroll);

        using (context.PushClip(new Rect(0, rulerHeight, width, rowsHeight)))
        {
            var first = Math.Max(0, (int)Math.Floor(_scrollY / rowHeight));
            var last = Math.Min(rows.Count - 1, (int)Math.Floor((_scrollY + rowsHeight) / rowHeight));
            for (var i = first; i <= last; i++)
            {
                var y = rulerHeight + (i * rowHeight) - (float)_scrollY;
                DrawRow(context, vm, rows[i], y, rowHeight, width, canvasLeft, canvasRight, canvasWidth);
            }
        }

        var brush = _pendingBrush ?? vm.Range;
        if (brush is { } range)
        {
            var x1 = canvasLeft + ((float)vm.Viewport.FractionAt(range.Start) * canvasWidth);
            var x2 = canvasLeft + ((float)vm.Viewport.FractionAt(range.End) * canvasWidth);
            var left = Math.Clamp(Math.Min(x1, x2), canvasLeft, canvasRight);
            var right = Math.Clamp(Math.Max(x1, x2), canvasLeft, canvasRight);
            if (right > left)
            {
                context.FillRectangle(new SolidColorBrush(ToColor(_primary), 0.14), new Rect(left, rulerHeight, right - left, rowsHeight));
                // ReSharper disable once RedundantArgumentDefaultValue
                var pen = new Pen(_primary, 1);
                context.DrawLine(pen, new Point(left, rulerHeight), new Point(left, height));
                context.DrawLine(pen, new Point(right, rulerHeight), new Point(right, height));
            }
        }

        DrawScrollbar(context, width, rulerHeight, totalHeight, rowsHeight, maxScroll);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var vm = _vm;
        if (vm is null)
        {
            return;
        }

        var point = e.GetPosition(this);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        e.Pointer.Capture(this);
        _dragStart = point;
        _dragLastX = (float)point.X;
        _dragLastY = (float)point.Y;
        _pendingBrush = null;

        if (MaxScroll() > 0 && point.X >= Bounds.Width - _scrollbarWidth)
        {
            _dragMode = DragMode.Scrollbar;
            SetScrollFromThumb((float)point.Y);
            e.Handled = true;
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            _dragMode = DragMode.Brush;
            _brushAnchor = TimeAtX((float)point.X);
            _pendingBrush = new TimeRange(_brushAnchor, _brushAnchor);
            InvalidateVisual();
            e.Handled = true;
            return;
        }

        _dragMode = DragMode.ClickOrPan;
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragMode == DragMode.None)
        {
            return;
        }

        var point = e.GetPosition(this);
        var dx = point.X - _dragStart.X;
        var dy = point.Y - _dragStart.Y;

        switch (_dragMode)
        {
            case DragMode.Scrollbar:
                SetScrollFromThumb((float)point.Y);
                break;

            case DragMode.Brush:
                _pendingBrush = MakeBrush(TimeAtX((float)point.X));
                InvalidateVisual();
                break;

            case DragMode.ClickOrPan:
                if (Math.Abs(dx) > 4 && Math.Abs(dx) >= Math.Abs(dy))
                {
                    _dragMode = DragMode.Pan;
                    PanTo((float)point.X);
                }
                else if (Math.Abs(dy) > 8 && Math.Abs(dy) > Math.Abs(dx))
                {
                    _dragMode = DragMode.Scroll;
                    ScrollBy(_dragLastY - (float)point.Y);
                    _dragLastY = (float)point.Y;
                }

                break;

            case DragMode.Pan:
                PanTo((float)point.X);
                break;

            case DragMode.Scroll:
                ScrollBy(_dragLastY - (float)point.Y);
                _dragLastY = (float)point.Y;
                break;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        e.Pointer.Capture(null);
        var mode = _dragMode;
        _dragMode = DragMode.None;
        var point = e.GetPosition(this);

        if (mode == DragMode.ClickOrPan
            && Math.Abs(point.X - _dragStart.X) <= 4
            && Math.Abs(point.Y - _dragStart.Y) <= 4)
        {
            SelectAt(point);
        }
        else if (mode == DragMode.Brush)
        {
            var range = _pendingBrush;
            _pendingBrush = null;
            if (range is { } r && r.End > r.Start && _vm is not null)
            {
                _vm.Range = r;
            }

            InvalidateVisual();
        }
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var vm = _vm;
        var delta = e.Delta.Y;
        if (vm is null || delta == 0)
        {
            return;
        }

        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            ScrollBy(-Math.Sign(delta) * 3 * vm.Settings.RowHeight);
        }
        else
        {
            var point = e.GetPosition(this);
            var fraction = Math.Clamp((point.X - _canvasLeft) / CanvasWidth, 0, 1);
            vm.ZoomAt(delta > 0 ? 1.25 : 0.8, fraction);
        }

        e.Handled = true;
    }

    private void Attach()
    {
        if (_vm is null || _subscribed)
        {
            return;
        }

        _subscribed = true;
        _vm.VisualInvalidated += OnVisualInvalidated;
        _vm.RevealSpanRequested += EnsureVisible;
        InvalidateVisual();
    }

    private void Detach()
    {
        if (_vm is null || !_subscribed)
        {
            return;
        }

        _subscribed = false;
        _vm.VisualInvalidated -= OnVisualInvalidated;
        _vm.RevealSpanRequested -= EnsureVisible;
    }

    private void OnVisualInvalidated() => InvalidateVisual();

    /// <summary>Scrolls the rows so the span at <paramref name="spanId"/> is inside the visible area.</summary>
    private void EnsureVisible(long spanId)
    {
        if (_vm is null)
        {
            return;
        }

        var rows = _vm.View.Rows;
        var rowHeight = _vm.Settings.RowHeight;
        var rowsHeight = Bounds.Height - Metrics.TimelineRulerHeight;
        if (rowsHeight <= 0)
        {
            return;
        }

        for (var i = 0; i < rows.Count; i++)
        {
            if (rows[i].Span.Id != spanId)
            {
                continue;
            }

            var top = i * rowHeight;
            var bottom = top + rowHeight;
            if (top < _scrollY)
            {
                _scrollY = top;
            }
            else if (bottom > _scrollY + rowsHeight)
            {
                _scrollY = bottom - rowsHeight;
            }

            _scrollY = Math.Clamp(_scrollY, 0, MaxScroll());
            InvalidateVisual();
            return;
        }
    }

    private void DrawRuler(DrawingContext context, RunExplorerViewModel vm, float width, float canvasLeft, float canvasWidth, float rulerHeight)
    {
        context.FillRectangle(_bgLow, new Rect(0, 0, width, rulerHeight));
        // ReSharper disable once RedundantArgumentDefaultValue
        var pen = new Pen(_hairline, 1);
        context.DrawLine(pen, new Point(0, rulerHeight - 0.5f), new Point(width, rulerHeight - 0.5f));
        context.DrawLine(pen, new Point(canvasLeft, 0), new Point(canvasLeft, rulerHeight));

        DrawText(context, "Source · Span", Fonts.Sans, FontWeight.Normal, 11, _variant, 12, 0, canvasLeft - 16, rulerHeight, TextAlignment.Left);

        // ReSharper disable once RedundantArgumentDefaultValue
        var ticks = vm.Viewport.GetRulerTicks(3);
        for (var i = 0; i < ticks.Count; i++)
        {
            var tick = ticks[i];
            var x = canvasLeft + ((float)tick.Fraction * canvasWidth);
            var label = ValueFormatter.FormatRelative(tick.Time, vm.Settings.Duration);
            if (i == 0)
            {
                DrawText(context, label, Fonts.Mono, FontWeight.Normal, 11, _variant, x + 6, 0, 120, rulerHeight, TextAlignment.Left);
            }
            else if (i == ticks.Count - 1)
            {
                DrawText(context, label, Fonts.Mono, FontWeight.Normal, 11, _variant, x - 126, 0, 120, rulerHeight, TextAlignment.Right);
            }
            else
            {
                DrawText(context, label, Fonts.Mono, FontWeight.Normal, 11, _variant, x + 4, 0, 120, rulerHeight, TextAlignment.Left);
            }
        }
    }

    private void DrawRow(DrawingContext context, RunExplorerViewModel vm, TimelineRow row, float y, float rowHeight, float width, float canvasLeft, float canvasRight, float canvasWidth)
    {
        var span = row.Span;
        var isSelected = vm.SelectedSpanId == span.Id;
        var isOpen = row.IsOpen;

        context.FillRectangle(isSelected ? _bgLow : _bgLowest, new Rect(0, y, width, rowHeight));
        // ReSharper disable once RedundantArgumentDefaultValue
        var hairline = new Pen(_hairline, 1);
        context.DrawLine(hairline, new Point(0, y + rowHeight - 0.5f), new Point(width, y + rowHeight - 0.5f));
        context.DrawLine(hairline, new Point(canvasLeft, y), new Point(canvasLeft, y + rowHeight));

        var indent = 12 + (row.Depth * 12);
        var gutterWidth = canvasLeft - indent - 8;
        var sourceWidth = Math.Min(MeasureText(span.Source, Fonts.Mono, FontWeight.Normal, 11), gutterWidth);
        DrawText(context, span.Source, Fonts.Mono, FontWeight.Normal, 11, isOpen ? _warning : _variant, indent, y, gutterWidth, rowHeight, TextAlignment.Left);

        var nameX = indent + sourceWidth + 8;
        var nameWidth = canvasLeft - nameX - 8;
        if (nameWidth > 12)
        {
            DrawText(context, span.Name, Fonts.Sans, FontWeight.Normal, 12, isSelected ? _primary : _onSurface, nameX, y, nameWidth, rowHeight, TextAlignment.Left);
        }

        var bar = vm.Viewport.GetBar(vm.Analysis.RelativeStart(span), vm.Analysis.RelativeEnd(span));
        if (bar is null)
        {
            return;
        }

        var barX = canvasLeft + ((float)bar.Value.Left * canvasWidth);
        var barWidth = Math.Max(2f, (float)bar.Value.Width * canvasWidth);
        if (barX + barWidth > canvasRight)
        {
            barWidth = Math.Max(2f, canvasRight - barX);
        }

        var barY = y + ((rowHeight - _barHeight) / 2f);
        IBrush fill;
        IBrush stroke;
        IBrush textColor;
        float strokeSize;
        if (isSelected)
        {
            fill = _primaryContainer;
            stroke = _primary;
            textColor = _onPrimaryContainer;
            strokeSize = 2;
        }
        else if (isOpen)
        {
            fill = _warningContainer;
            stroke = _warning;
            textColor = _onWarningContainer;
            strokeSize = 1;
        }
        else
        {
            fill = _barFill;
            stroke = _barStroke;
            textColor = _onSurface;
            strokeSize = 1;
        }

        var barRect = new Rect(barX, barY, barWidth, _barHeight);
        context.FillRectangle(fill, barRect);
        var barPen = isOpen
            ? new Pen(stroke, strokeSize, new DashStyle(new double[] { 3, 2 }, 0))
            : new Pen(stroke, strokeSize);
        // ReSharper disable once RedundantArgumentDefaultValue
        context.DrawRectangle(barPen, barRect, 0);

        if (barWidth >= 26)
        {
            using (context.PushClip(new Rect(barX + 4, barY, barWidth - 8, _barHeight)))
            {
                if (isOpen)
                {
                    DrawText(context, "open", Fonts.Mono, FontWeight.Normal, 11, textColor, barX + 6, barY, barWidth - 12, _barHeight, TextAlignment.Left);
                }
                else
                {
                    var duration = ValueFormatter.FormatDuration(span.Duration, vm.Settings.Duration);
                    var durationWidth = MeasureText(duration, Fonts.Mono, FontWeight.Normal, 11);
                    if (barWidth > durationWidth + 24)
                    {
                        DrawText(context, duration, Fonts.Mono, FontWeight.Normal, 11, textColor, barX, barY, barWidth - 6, _barHeight, TextAlignment.Right);
                    }

                    if (barWidth > durationWidth + 44)
                    {
                        DrawText(context, span.Name, Fonts.Mono, FontWeight.Normal, 11, textColor, barX + 6, barY, barWidth - durationWidth - 14, _barHeight, TextAlignment.Left);
                    }
                }
            }
        }
    }

    private void DrawScrollbar(DrawingContext context, float width, float rulerHeight, float totalHeight, float rowsHeight, float maxScroll)
    {
        if (maxScroll <= 0)
        {
            return;
        }

        var trackX = width - _scrollbarWidth + 2;
        var trackWidth = _scrollbarWidth - 4;
        var trackY = rulerHeight + 2;
        var trackHeight = rowsHeight - 4;
        context.FillRectangle(_track, new Rect(trackX, trackY, trackWidth, trackHeight));
        var thumbHeight = Math.Max(24f, trackHeight * (rowsHeight / totalHeight));
        var thumbY = trackY + ((trackHeight - thumbHeight) * (float)(_scrollY / maxScroll));
        context.FillRectangle(_thumb, new Rect(trackX, thumbY, trackWidth, thumbHeight));
    }

    private static void DrawText(DrawingContext context, string text, FontFamily family, FontWeight weight, double size, IBrush brush, double x, double y, double width, double height, TextAlignment alignment)
    {
        if (width <= 0 || height <= 0)
        {
            return;
        }

        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, weight),
            size,
            brush)
        {
            MaxTextWidth = width,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
            TextAlignment = alignment,
        };
        context.DrawText(formatted, new Point(x, y + Math.Max(0, (height - formatted.Height) / 2)));
    }

    private static double MeasureText(string text, FontFamily family, FontWeight weight, double size)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var formatted = new FormattedText(
            text,
            CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight,
            new Typeface(family, FontStyle.Normal, weight),
            size,
            Brushes.Black);
        return formatted.Width;
    }

    private static Color ToColor(IBrush brush)
        => brush is SolidColorBrush solid ? solid.Color : Colors.Transparent;

    private double MaxScroll()
    {
        if (_vm is null)
        {
            return 0;
        }

        var rowsHeight = Bounds.Height - Metrics.TimelineRulerHeight;
        if (rowsHeight <= 0)
        {
            return 0;
        }

        return Math.Max(0, (_vm.View.Rows.Count * _vm.Settings.RowHeight) - rowsHeight);
    }

    private float CanvasWidth => Math.Max(1f, (float)(Bounds.Width - Metrics.TimelineGutterWidth - _scrollbarWidth));

    private TimeSpan TimeAtX(float x)
    {
        var vm = _vm;
        if (vm is null)
        {
            return TimeSpan.Zero;
        }

        var fraction = Math.Clamp((x - _canvasLeft) / CanvasWidth, 0, 1);
        return vm.Viewport.TimeAtFraction(fraction);
    }

    private TimeRange MakeBrush(TimeSpan current)
        => _brushAnchor <= current ? new TimeRange(_brushAnchor, current) : new TimeRange(current, _brushAnchor);

    private void PanTo(float x)
    {
        if (_vm is null)
        {
            return;
        }

        var delta = (x - _dragLastX) / CanvasWidth;
        _vm.PanByFraction(-delta);
        _dragLastX = x;
    }

    private void SelectAt(Point point)
    {
        var vm = _vm;
        if (vm is null)
        {
            return;
        }

        var rulerHeight = Metrics.TimelineRulerHeight;
        if (point.Y < rulerHeight)
        {
            return;
        }

        var rows = vm.View.Rows;
        var index = (int)Math.Floor((_scrollY + point.Y - rulerHeight) / vm.Settings.RowHeight);
        if (index >= 0 && index < rows.Count)
        {
            vm.SelectFromTimeline(rows[index].Span.Id);
        }
    }

    private void ScrollBy(double delta)
    {
        var max = MaxScroll();
        if (max <= 0)
        {
            return;
        }

        _scrollY = Math.Clamp(_scrollY + delta, 0, max);
        InvalidateVisual();
    }

    private void SetScrollFromThumb(float y)
    {
        if (_vm is null)
        {
            return;
        }

        var maxScroll = MaxScroll();
        if (maxScroll <= 0)
        {
            return;
        }

        var rowsHeight = Bounds.Height - Metrics.TimelineRulerHeight;
        var totalHeight = _vm.View.Rows.Count * _vm.Settings.RowHeight;
        if (totalHeight <= rowsHeight)
        {
            return;
        }

        var trackY = Metrics.TimelineRulerHeight + 2;
        var trackHeight = rowsHeight - 4;
        var thumbHeight = Math.Max(24.0, trackHeight * (rowsHeight / totalHeight));
        var usable = Math.Max(1, trackHeight - thumbHeight);
        var ratio = Math.Clamp((y - trackY - (thumbHeight / 2)) / usable, 0, 1);
        _scrollY = ratio * maxScroll;
        InvalidateVisual();
    }
}
