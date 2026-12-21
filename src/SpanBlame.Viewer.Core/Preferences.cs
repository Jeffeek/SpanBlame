using System.Text.Json;
using System.Text.Json.Serialization;

namespace SpanBlame.Viewer.Core;

/// <summary>One recently opened snapshot, with the summary cached for the Start view.</summary>
public sealed record RecentFile(string Path, int SpanCount, long DurationTicks, DateTimeOffset CapturedAt)
{
    public string FileName => System.IO.Path.GetFileName(Path);

    public string Folder => System.IO.Path.GetDirectoryName(Path) ?? string.Empty;

    public TimeSpan Duration => TimeSpan.FromTicks(DurationTicks);
}

/// <summary>In-memory view of prefs.json: user settings plus the recent snapshot list.</summary>
public sealed class ViewerPreferences
{
    public ViewerSettings Settings { get; set; } = ViewerSettings.Default;

    public List<RecentFile> RecentFiles { get; } = [];

    public const int MaxRecentEntries = 50;

    /// <summary>Records <paramref name="entry"/> at the top of the recent list, dropping duplicates and old entries.</summary>
    public void RecordRecent(RecentFile entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        RecentFiles.RemoveAll(r => string.Equals(r.Path, entry.Path, StringComparison.OrdinalIgnoreCase));
        RecentFiles.Insert(0, entry);
        TrimRecent();
    }

    public bool RemoveRecent(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return RecentFiles.RemoveAll(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase)) > 0;
    }

    public void ClearRecent() => RecentFiles.Clear();

    public void ApplySettings(ViewerSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Settings = settings.Normalized();
        TrimRecent();
    }

    private void TrimRecent()
    {
        var max = Math.Clamp(Settings.MaxRecentFiles, 1, MaxRecentEntries);
        if (RecentFiles.Count > max)
        {
            RecentFiles.RemoveRange(max, RecentFiles.Count - max);
        }
    }
}

/// <summary>Loads and saves prefs.json. A missing or unreadable file yields the defaults.</summary>
public sealed class ViewerPreferencesStore
{
    public const string FolderName = "SpanBlame.Viewer";
    public const string FileName = "prefs.json";

    private readonly string _path;

    public ViewerPreferencesStore(string? path = null)
    {
        _path = path ?? DefaultPath;
    }

    /// <summary>%AppData%\SpanBlame.Viewer\prefs.json</summary>
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        FolderName,
        FileName);

    public string FilePath => _path;

    public ViewerPreferences Load()
    {
        if (!File.Exists(_path))
        {
            return new ViewerPreferences();
        }

        try
        {
            var json = File.ReadAllText(_path);
            var dto = JsonSerializer.Deserialize(json, ViewerJsonContext.Default.PreferencesDto);
            return dto is null ? new ViewerPreferences() : FromDto(dto);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new ViewerPreferences();
        }
    }

    public void Save(ViewerPreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(_path, JsonSerializer.Serialize(ToDto(preferences), ViewerJsonContext.Default.PreferencesDto));
    }

    private static ViewerPreferences FromDto(PreferencesDto dto)
    {
        var preferences = new ViewerPreferences();
        var s = dto.Settings;
        var settings = new ViewerSettings
        {
            Theme = ParseEnum(s?.Theme, ThemePreference.System),
            Density = ParseEnum(s?.Density, RowDensity.Compact),
            Bytes = ParseEnum(s?.Bytes, ByteUnits.Si),
            Duration = ParseEnum(s?.Duration, DurationFormat.Auto),
            MaxRecentFiles = s?.MaxRecentFiles ?? ViewerSettings.DefaultMaxRecentFiles,
        };
        preferences.ApplySettings(settings);

        if (dto.RecentFiles is not null)
        {
            foreach (var r in dto.RecentFiles)
            {
                if (string.IsNullOrWhiteSpace(r.Path))
                {
                    continue;
                }

                var entry = new RecentFile(
                    r.Path,
                    r.SpanCount,
                    r.DurationTicks,
                    r.CapturedAt ?? DateTimeOffset.MinValue);
                if (!preferences.RecentFiles.Any(e => string.Equals(e.Path, entry.Path, StringComparison.OrdinalIgnoreCase)))
                {
                    preferences.RecentFiles.Add(entry);
                }
            }

            preferences.ApplySettings(settings);
        }

        return preferences;
    }

    private static PreferencesDto ToDto(ViewerPreferences preferences)
    {
        return new PreferencesDto
        {
            Settings = new SettingsDto
            {
                Theme = preferences.Settings.Theme.ToString(),
                Density = preferences.Settings.Density.ToString(),
                Bytes = preferences.Settings.Bytes.ToString(),
                Duration = preferences.Settings.Duration.ToString(),
                MaxRecentFiles = preferences.Settings.MaxRecentFiles,
            },
            RecentFiles =
            [
                .. preferences.RecentFiles.Select(static r => new RecentFileDto
                {
                    Path = r.Path,
                    SpanCount = r.SpanCount,
                    DurationTicks = r.DurationTicks,
                    CapturedAt = r.CapturedAt,
                }),
            ],
        };
    }

    private static TEnum ParseEnum<TEnum>(string? value, TEnum fallback) where TEnum : struct, Enum
        => Enum.TryParse<TEnum>(value, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : fallback;
}

internal sealed class PreferencesDto
{
    public SettingsDto? Settings { get; set; }

    public List<RecentFileDto>? RecentFiles { get; set; }
}

internal sealed class SettingsDto
{
    public string? Theme { get; set; }

    public string? Density { get; set; }

    public string? Bytes { get; set; }

    public string? Duration { get; set; }

    public int? MaxRecentFiles { get; set; }
}

internal sealed class RecentFileDto
{
    public string? Path { get; set; }

    public int SpanCount { get; set; }

    public long DurationTicks { get; set; }

    public DateTimeOffset? CapturedAt { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(PreferencesDto))]
internal sealed partial class ViewerJsonContext : JsonSerializerContext;
