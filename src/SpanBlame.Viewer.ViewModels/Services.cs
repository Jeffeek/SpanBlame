using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>Picks snapshot files in the host UI framework.</summary>
public interface ISnapshotPicker
{
    Task<string?> PickOneAsync();

    Task<IReadOnlyList<string>> PickMultipleAsync();
}

/// <summary>Copies text to the host clipboard.</summary>
public interface IClipboardService
{
    Task SetTextAsync(string text);
}

/// <summary>Applies the user's theme preference in the host UI framework.</summary>
public interface IThemeService
{
    void Apply(ThemePreference preference);
}
