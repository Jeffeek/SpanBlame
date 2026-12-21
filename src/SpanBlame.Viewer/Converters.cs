using Avalonia.Data.Converters;
using Avalonia.Media;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Maps semantic view-model state to palette brushes, keeping colors in the view layer.</summary>
public static class Conv
{
    public static readonly IValueConverter ActiveText = new FuncValueConverter<bool, IBrush>(
        active => Ui.Brush(active ? Palette.Current.Primary : Palette.Current.OnSurfaceVariant));

    public static readonly IValueConverter DeltaText = new FuncValueConverter<DeltaDirection, IBrush>(
        direction => Ui.Brush(DirectionColor(direction)));

    public static readonly IValueConverter BadgeBackground = new FuncValueConverter<DeltaDirection, IBrush>(
        direction => Ui.Brush(direction switch
        {
            DeltaDirection.Regression => Palette.Current.RegressionContainer,
            DeltaDirection.Improvement => Palette.Current.ImprovementContainer,
            _ => Palette.Current.SurfaceContainerHigh,
        }));

    public static readonly IValueConverter BadgeForeground = new FuncValueConverter<DeltaDirection, IBrush>(
        direction => Ui.Brush(direction switch
        {
            DeltaDirection.Regression => Palette.Current.OnRegressionContainer,
            DeltaDirection.Improvement => Palette.Current.OnImprovementContainer,
            _ => Palette.Current.OnSurfaceVariant,
        }));

    public static readonly IValueConverter TabUnderline = new FuncValueConverter<bool, IBrush>(
        active => active ? Ui.Brush(Palette.Current.Primary) : Brushes.Transparent);

    public static readonly IValueConverter MissingText = new FuncValueConverter<bool, IBrush>(
        missing => Ui.Brush(missing ? Palette.Current.OnSurfaceVariant : Palette.Current.OnSurface));

    public static readonly IValueConverter SubtitleText = new FuncValueConverter<bool, IBrush>(
        missing => Ui.Brush(missing ? Palette.Current.Error : Palette.Current.OnSurfaceVariant));

    public static readonly IValueConverter Strikethrough = new FuncValueConverter<bool, TextDecorationCollection?>(
        missing => missing ? TextDecorations.Strikethrough : null);

    public static readonly IValueConverter OpenValueText = new FuncValueConverter<bool, IBrush>(
        isOpen => Ui.Brush(isOpen ? Palette.Current.Warning : Palette.Current.OnSurface));

    private static Color DirectionColor(DeltaDirection direction) => direction switch
    {
        DeltaDirection.Regression => Palette.Current.Regression,
        DeltaDirection.Improvement => Palette.Current.Improvement,
        _ => Palette.Current.OnSurfaceVariant,
    };
}
