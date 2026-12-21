using Avalonia.Media;

namespace SpanBlame.Viewer;

/// <summary>Embedded font families. Text-style presets live in Theme/Tokens.axaml as style classes.</summary>
public static class Fonts
{
    private const string _baseUri = "avares://SpanBlame.Viewer/Resources/Fonts#";

    public static readonly FontFamily Sans = new(_baseUri + "IBM Plex Sans");
    public static readonly FontFamily Mono = new(_baseUri + "IBM Plex Mono");
    public static readonly FontFamily Headline = new(_baseUri + "Space Grotesk");
    public static readonly FontFamily Icons = new(_baseUri + "Material Icons");
}

/// <summary>Fixed layout dimensions used by the custom-drawn timeline.</summary>
public static class Metrics
{
    public const double TimelineGutterWidth = 220;
    public const double TimelineRulerHeight = 24;
}
