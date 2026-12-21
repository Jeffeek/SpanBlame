using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;

namespace SpanBlame.Viewer;

/// <summary>Semantic color tokens from the SpanBlame.Viewer design system, in light and dark variants.</summary>
public sealed class Palette
{
    public required Color Primary { get; init; }
    public required Color OnPrimary { get; init; }
    public required Color PrimaryContainer { get; init; }
    public required Color OnPrimaryContainer { get; init; }
    public required Color Secondary { get; init; }
    public required Color OnSecondary { get; init; }
    public required Color SecondaryContainer { get; init; }
    public required Color OnSecondaryContainer { get; init; }
    public required Color Error { get; init; }
    public required Color OnError { get; init; }
    public required Color ErrorContainer { get; init; }
    public required Color OnErrorContainer { get; init; }
    public required Color Regression { get; init; }
    public required Color OnRegression { get; init; }
    public required Color RegressionContainer { get; init; }
    public required Color OnRegressionContainer { get; init; }
    public required Color Improvement { get; init; }
    public required Color OnImprovement { get; init; }
    public required Color ImprovementContainer { get; init; }
    public required Color OnImprovementContainer { get; init; }
    public required Color Warning { get; init; }
    public required Color OnWarning { get; init; }
    public required Color WarningContainer { get; init; }
    public required Color OnWarningContainer { get; init; }
    public required Color Background { get; init; }
    public required Color OnBackground { get; init; }
    public required Color Surface { get; init; }
    public required Color SurfaceDim { get; init; }
    public required Color SurfaceBright { get; init; }
    public required Color SurfaceContainerLowest { get; init; }
    public required Color SurfaceContainerLow { get; init; }
    public required Color SurfaceContainer { get; init; }
    public required Color SurfaceContainerHigh { get; init; }
    public required Color SurfaceContainerHighest { get; init; }
    public required Color OnSurface { get; init; }
    public required Color OnSurfaceVariant { get; init; }
    public required Color Outline { get; init; }
    public required Color OutlineVariant { get; init; }
    public required Color InverseSurface { get; init; }
    public required Color InverseOnSurface { get; init; }

    public static Palette Light { get; } = new()
    {
        Primary = Hex("#A84B08"),
        OnPrimary = Hex("#FFFFFF"),
        PrimaryContainer = Hex("#FDEBD9"),
        OnPrimaryContainer = Hex("#5C2602"),
        Secondary = Hex("#5E594F"),
        OnSecondary = Hex("#FFFFFF"),
        SecondaryContainer = Hex("#EAE6DE"),
        OnSecondaryContainer = Hex("#2B2823"),
        Error = Hex("#B91C1C"),
        OnError = Hex("#FFFFFF"),
        ErrorContainer = Hex("#FEE2E2"),
        OnErrorContainer = Hex("#7F1D1D"),
        Regression = Hex("#B91C1C"),
        OnRegression = Hex("#FFFFFF"),
        RegressionContainer = Hex("#FEE2E2"),
        OnRegressionContainer = Hex("#7F1D1D"),
        Improvement = Hex("#0F766E"),
        OnImprovement = Hex("#FFFFFF"),
        ImprovementContainer = Hex("#CCFBF1"),
        OnImprovementContainer = Hex("#115E59"),
        Warning = Hex("#9A5B00"),
        OnWarning = Hex("#FFFFFF"),
        WarningContainer = Hex("#FEF3C7"),
        OnWarningContainer = Hex("#78350F"),
        Background = Hex("#FAF8F5"),
        OnBackground = Hex("#1C1A17"),
        Surface = Hex("#FAF8F5"),
        SurfaceDim = Hex("#E8E4DC"),
        SurfaceBright = Hex("#FFFFFF"),
        SurfaceContainerLowest = Hex("#FFFFFF"),
        SurfaceContainerLow = Hex("#F3F0EA"),
        SurfaceContainer = Hex("#EAE6DE"),
        SurfaceContainerHigh = Hex("#E0DBD1"),
        SurfaceContainerHighest = Hex("#D4CFC5"),
        OnSurface = Hex("#1C1A17"),
        OnSurfaceVariant = Hex("#5E594F"),
        Outline = Hex("#7D776C"),
        OutlineVariant = Hex("#D4CFC5"),
        InverseSurface = Hex("#252320"),
        InverseOnSurface = Hex("#F3F0EA"),
    };

    public static Palette Dark { get; } = new()
    {
        Primary = Hex("#E58A3C"),
        OnPrimary = Hex("#2E1300"),
        PrimaryContainer = Hex("#4A2408"),
        OnPrimaryContainer = Hex("#FFDCC2"),
        Secondary = Hex("#A39E93"),
        OnSecondary = Hex("#1C1A17"),
        SecondaryContainer = Hex("#282521"),
        OnSecondaryContainer = Hex("#D6D1C7"),
        Error = Hex("#F87171"),
        OnError = Hex("#450A0A"),
        ErrorContainer = Hex("#5C1414"),
        OnErrorContainer = Hex("#FECACA"),
        Regression = Hex("#FCA5A5"),
        OnRegression = Hex("#450A0A"),
        RegressionContainer = Hex("#5C1414"),
        OnRegressionContainer = Hex("#FECACA"),
        Improvement = Hex("#5EEAD4"),
        OnImprovement = Hex("#042F2E"),
        ImprovementContainer = Hex("#134E4A"),
        OnImprovementContainer = Hex("#CCFBF1"),
        Warning = Hex("#FCD34D"),
        OnWarning = Hex("#451A03"),
        WarningContainer = Hex("#4A3508"),
        OnWarningContainer = Hex("#FEF3C7"),
        Background = Hex("#131210"),
        OnBackground = Hex("#ECE9E2"),
        Surface = Hex("#131210"),
        SurfaceDim = Hex("#0E0D0B"),
        SurfaceBright = Hex("#2A2824"),
        SurfaceContainerLowest = Hex("#0E0D0B"),
        SurfaceContainerLow = Hex("#191815"),
        SurfaceContainer = Hex("#201E1B"),
        SurfaceContainerHigh = Hex("#282521"),
        SurfaceContainerHighest = Hex("#33302A"),
        OnSurface = Hex("#ECE9E2"),
        OnSurfaceVariant = Hex("#A39E93"),
        Outline = Hex("#7D776C"),
        OutlineVariant = Hex("#33302A"),
        InverseSurface = Hex("#ECE9E2"),
        InverseOnSurface = Hex("#1C1A17"),
    };

    public static Palette Current => Application.Current?.ActualThemeVariant == ThemeVariant.Dark ? Dark : Light;

    private static Color Hex(string value) => Color.Parse(value);
}
