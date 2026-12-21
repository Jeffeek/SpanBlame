namespace SpanBlame.Viewer.Core;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

public enum RowDensity
{
    Compact,
    Comfortable,
}

public enum ByteUnits
{
    Si,
    Iec,
}

public enum DurationFormat
{
    Auto,
    AlwaysMilliseconds,
}

/// <summary>User preferences persisted in prefs.json.</summary>
public sealed record ViewerSettings
{
    public const double CompactRowHeight = 26;
    public const double ComfortableRowHeight = 32;
    public const int DefaultMaxRecentFiles = 20;

    public static IReadOnlyList<int> RecentHistoryOptions { get; } = [10, 20, 50];

    public ThemePreference Theme { get; init; } = ThemePreference.System;

    public RowDensity Density { get; init; } = RowDensity.Compact;

    public ByteUnits Bytes { get; init; } = ByteUnits.Si;

    public DurationFormat Duration { get; init; } = DurationFormat.Auto;

    public int MaxRecentFiles { get; init; } = DefaultMaxRecentFiles;

    /// <summary>Table and timeline row height for the selected density.</summary>
    public double RowHeight => Density == RowDensity.Compact ? CompactRowHeight : ComfortableRowHeight;

    public static ViewerSettings Default { get; } = new();

    /// <summary>Clamps <see cref="MaxRecentFiles"/> to one of the offered history sizes.</summary>
    public ViewerSettings Normalized() => this with
    {
        MaxRecentFiles = RecentHistoryOptions.Contains(MaxRecentFiles) ? MaxRecentFiles : DefaultMaxRecentFiles,
    };
}
