using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Media;
using Avalonia.Reactive;
using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Resolves palette brushes from theme resources so they recolor on theme switch.</summary>
public static class ThemeBrushes
{
    /// <summary>Live brush whose Color follows the named theme resource across theme variants.</summary>
    /// <param name="key">A palette resource key; accepts either the "...Color" or "...Brush" form.</param>
    public static IBrush Live(string key)
    {
        if (key == "Transparent")
        {
            return Brushes.Transparent;
        }

        // SolidColorBrush.Color binds to a Color; the theme exposes both Color and Brush forms.
        var colorKey = key.EndsWith("Brush", StringComparison.Ordinal)
            ? string.Concat(key.AsSpan(0, key.Length - 5), "Color")
            : key;

        var brush = new SolidColorBrush();
        if (Application.Current is { } app)
        {
            brush.Bind(SolidColorBrush.ColorProperty, app.GetResourceObservable(colorKey));
        }

        return brush;
    }
}

/// <summary>Binds a bool to one of two theme-resource brushes.</summary>
public sealed class ThemeBrushConverter : IValueConverter
{
    private readonly string _whenTrue;
    private readonly string _whenFalse;

    public ThemeBrushConverter(string whenTrue, string whenFalse)
    {
        _whenTrue = whenTrue;
        _whenFalse = whenFalse;
    }

    public object Convert(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => ThemeBrushes.Live(value is true ? _whenTrue : _whenFalse);

    public object ConvertBack(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>Duration cell: open spans warn, selected rows use container ink.</summary>
public sealed class DurationCellConverter : IMultiValueConverter
{
    public object Convert(IList<object?> values, global::System.Type targetType, object? parameter, CultureInfo culture)
    {
        var open = values.Count > 0 && values[0] is true;
        var selected = values.Count > 1 && values[1] is true;
        var key = open ? "WarningBrush" : selected ? "OnPrimaryContainerBrush" : "OnSurfaceBrush";
        return ThemeBrushes.Live(key);
    }
}

/// <summary>Maps a delta direction to its themed text brush.</summary>
public sealed class DeltaTextConverter : IValueConverter
{
    public object Convert(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => ThemeBrushes.Live(value switch
        {
            DeltaDirection.Regression => "RegressionBrush",
            DeltaDirection.Improvement => "ImprovementBrush",
            _ => "OnSurfaceVariantBrush",
        });

    public object ConvertBack(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>Badge background for a delta direction (regression container, neutral surface).</summary>
public sealed class DeltaBadgeBackgroundConverter : IValueConverter
{
    public object Convert(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => ThemeBrushes.Live(value switch
        {
            DeltaDirection.Regression => "RegressionContainerBrush",
            DeltaDirection.Improvement => "ImprovementContainerBrush",
            _ => "SurfaceContainerHighBrush",
        });

    public object ConvertBack(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>Badge foreground for a delta direction.</summary>
public sealed class DeltaBadgeForegroundConverter : IValueConverter
{
    public object Convert(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => ThemeBrushes.Live(value switch
        {
            DeltaDirection.Regression => "OnRegressionContainerBrush",
            DeltaDirection.Improvement => "OnImprovementContainerBrush",
            _ => "OnSurfaceVariantBrush",
        });

    public object ConvertBack(object? value, global::System.Type targetType, object? parameter, CultureInfo culture)
        => BindingOperations.DoNothing;
}

/// <summary>Diff row badge colors keyed by status: current-only flags the red container.</summary>
public static class DiffBadgeConverters
{
    public static readonly IValueConverter Background =
        new FuncValueConverter<DiffRowStatus, object>(
            static status => ThemeBrushes.Live(status == DiffRowStatus.CurrentOnly
                ? "RegressionContainerBrush"
                : "SurfaceContainerHighBrush"));

    public static readonly IValueConverter Foreground =
        new FuncValueConverter<DiffRowStatus, object>(
            static status => ThemeBrushes.Live(status == DiffRowStatus.CurrentOnly
                ? "OnRegressionContainerBrush"
                : "OnSurfaceVariantBrush"));
}

/// <summary>Tab-strip presentation helpers (icon glyph, visibility, title font).</summary>
public static class TabChrome
{
    public static readonly IValueConverter Glyph = new FuncValueConverter<TabIcon, string>(
        static icon => icon switch
        {
            TabIcon.Home => Icons.Home,
            TabIcon.Compare => Icons.CompareArrows,
            TabIcon.Settings => Icons.Settings,
            _ => string.Empty,
        });

    public static readonly IValueConverter HasGlyph = new FuncValueConverter<TabIcon, bool>(
        static icon => icon != TabIcon.None);

    public static readonly IValueConverter TitleFont = new FuncValueConverter<TabKind, FontFamily>(
        static kind => kind == TabKind.Run ? Fonts.Mono : Fonts.Sans);
}

/// <summary>Named converter instances for XAML bindings.</summary>
public static class Conv
{
    public static readonly IValueConverter RowBackground = new ThemeBrushConverter("PrimaryContainerBrush", "Transparent");

    public static readonly IValueConverter RowInk = new ThemeBrushConverter("OnPrimaryContainerBrush", "OnSurfaceBrush");

    public static readonly IValueConverter RowVariantInk = new ThemeBrushConverter("OnPrimaryContainerBrush", "OnSurfaceVariantBrush");

    public static readonly IValueConverter ActiveText = new ThemeBrushConverter("PrimaryBrush", "OnSurfaceVariantBrush");

    public static readonly IValueConverter TabUnderline = new ThemeBrushConverter("PrimaryBrush", "Transparent");

    public static readonly IValueConverter OpenValueText = new ThemeBrushConverter("WarningBrush", "OnSurfaceBrush");

    public static readonly IValueConverter MissingText = new ThemeBrushConverter("OnSurfaceVariantBrush", "OnSurfaceBrush");

    public static readonly IValueConverter SubtitleText = new ThemeBrushConverter("ErrorBrush", "OnSurfaceVariantBrush");

    public static readonly IValueConverter DeltaText = new DeltaTextConverter();

    public static readonly IValueConverter DeltaBadgeBackground = new DeltaBadgeBackgroundConverter();

    public static readonly IValueConverter DeltaBadgeForeground = new DeltaBadgeForegroundConverter();

    public static readonly IMultiValueConverter DurationCell = new DurationCellConverter();

    public static readonly IValueConverter Strikethrough = new FuncValueConverter<bool, TextDecorationCollection?>(
        static missing => missing ? TextDecorations.Strikethrough : null);
}
