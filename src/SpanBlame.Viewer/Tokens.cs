using Avalonia.Controls;
using Avalonia.Media;

namespace SpanBlame.Viewer;

public static class Fonts
{
    private const string BaseUri = "avares://SpanBlame.Viewer/Resources/Fonts#";

    public static readonly FontFamily Sans = new(BaseUri + "IBM Plex Sans");
    public static readonly FontFamily Mono = new(BaseUri + "IBM Plex Mono");
    public static readonly FontFamily Headline = new(BaseUri + "Space Grotesk");
    public static readonly FontFamily Icons = new(BaseUri + "Material Icons");
}

public readonly record struct TextStyle(FontFamily Family, double Size, FontWeight Weight = FontWeight.Normal);

public static class Type
{
    public static readonly TextStyle HeadlineLg = new(Fonts.Headline, 24, FontWeight.Bold);
    public static readonly TextStyle HeadlineMd = new(Fonts.Headline, 16, FontWeight.Bold);
    public static readonly TextStyle HeadlineSm = new(Fonts.Headline, 13, FontWeight.Bold);
    public static readonly TextStyle BodyMd = new(Fonts.Sans, 13);
    public static readonly TextStyle BodySm = new(Fonts.Sans, 12);
    public static readonly TextStyle LabelMd = new(Fonts.Sans, 12, FontWeight.Medium);
    public static readonly TextStyle LabelSm = new(Fonts.Sans, 12, FontWeight.Medium);
    public static readonly TextStyle MonoLg = new(Fonts.Mono, 15, FontWeight.SemiBold);
    public static readonly TextStyle MonoMd = new(Fonts.Mono, 12, FontWeight.Medium);
    public static readonly TextStyle MonoSm = new(Fonts.Mono, 12);
}

public static class Metrics
{
    public const double TabBarHeight = 34;
    public const double ToolbarHeight = 40;
    public const double PaneHeaderHeight = 32;
    public const double ButtonHeight = 32;
    public const double InspectorWidth = 320;
    public const double DiffInspectorWidth = 340;
    public const double TimelineGutterWidth = 220;
    public const double TimelineRulerHeight = 24;

    public const double Unit1 = 4;
    public const double Unit2 = 8;
    public const double Unit3 = 12;
    public const double Unit4 = 16;
    public const double Unit6 = 24;
    public const double Unit8 = 32;

    public const double RadiusXs = 2;
    public const double RadiusSm = 4;

    public static GridLength Px(double value) => new(value, GridUnitType.Pixel);

    public static GridLength Star => new(1, GridUnitType.Star);

    public static GridLength StarOf(double value) => new(value, GridUnitType.Star);

    public static GridLength Auto => GridLength.Auto;
}
