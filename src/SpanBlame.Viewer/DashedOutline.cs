using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace SpanBlame.Viewer;

/// <summary>Dashed 1px outline overlay for the dropzone. Not hit-test visible.</summary>
public sealed class DashedOutline : Control
{
    public static readonly StyledProperty<IBrush?> StrokeProperty =
        AvaloniaProperty.Register<DashedOutline, IBrush?>(nameof(Stroke));

    public IBrush? Stroke
    {
        get => GetValue(StrokeProperty);
        set => SetValue(StrokeProperty, value);
    }

    public DashedOutline() => IsHitTestVisible = false;

    public override void Render(DrawingContext context)
    {
        if (Stroke is null)
        {
            return;
        }

        var pen = new Pen(Stroke, 1, new DashStyle([4, 4], 0));
        // ReSharper disable once RedundantArgumentDefaultValue
        context.DrawRectangle(pen, new Rect(Bounds.Size), 0);
    }
}
