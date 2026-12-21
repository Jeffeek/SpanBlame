using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class PreferencesTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SpanBlame.Viewer.Tests", Guid.NewGuid().ToString("N"));

    private string PrefsPath => Path.Combine(_directory, "prefs.json");

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    private static RecentFile Recent(string name, int spans = 10, long durationTicks = 154200)
        => new(Path.Combine("C:", "captures", name), spans, durationTicks, new DateTimeOffset(2025, 12, 20, 13, 14, 0, TimeSpan.Zero));

    [Fact]
    public void Settings_Defaults()
    {
        var settings = ViewerSettings.Default;
        Assert.Equal(ThemePreference.System, settings.Theme);
        Assert.Equal(RowDensity.Compact, settings.Density);
        Assert.Equal(ByteUnits.Si, settings.Bytes);
        Assert.Equal(DurationFormat.Auto, settings.Duration);
        Assert.Equal(20, settings.MaxRecentFiles);
        Assert.Equal(26, settings.RowHeight);
        Assert.Equal(32, (settings with { Density = RowDensity.Comfortable }).RowHeight);
    }

    [Fact]
    public void Settings_Normalized_ClampsRecentHistory()
    {
        Assert.Equal(20, (ViewerSettings.Default with { MaxRecentFiles = 37 }).Normalized().MaxRecentFiles);
        Assert.Equal(10, (ViewerSettings.Default with { MaxRecentFiles = 10 }).Normalized().MaxRecentFiles);
        Assert.Equal(50, (ViewerSettings.Default with { MaxRecentFiles = 50 }).Normalized().MaxRecentFiles);
    }

    [Fact]
    public void Store_MissingFile_ReturnsDefaults()
    {
        var store = new ViewerPreferencesStore(PrefsPath);
        var prefs = store.Load();
        Assert.Empty(prefs.RecentFiles);
        Assert.Equal(ViewerSettings.Default, prefs.Settings);
    }

    [Fact]
    public void Store_RoundTripsSettingsAndRecentFiles()
    {
        var store = new ViewerPreferencesStore(PrefsPath);
        var prefs = new ViewerPreferences();
        prefs.ApplySettings(new ViewerSettings
        {
            Theme = ThemePreference.Dark,
            Density = RowDensity.Comfortable,
            Bytes = ByteUnits.Iec,
            Duration = DurationFormat.AlwaysMilliseconds,
            MaxRecentFiles = 50,
        });
        // ReSharper disable once RedundantArgumentDefaultValue
        prefs.RecordRecent(Recent("baseline.json", 1716, 154200));
        prefs.RecordRecent(Recent("current.json", 14300, 2561000));
        store.Save(prefs);

        var loaded = new ViewerPreferencesStore(PrefsPath).Load();

        Assert.Equal(ThemePreference.Dark, loaded.Settings.Theme);
        Assert.Equal(RowDensity.Comfortable, loaded.Settings.Density);
        Assert.Equal(ByteUnits.Iec, loaded.Settings.Bytes);
        Assert.Equal(DurationFormat.AlwaysMilliseconds, loaded.Settings.Duration);
        Assert.Equal(50, loaded.Settings.MaxRecentFiles);
        Assert.Equal(2, loaded.RecentFiles.Count);
        Assert.Equal("current.json", loaded.RecentFiles[0].FileName);
        Assert.Equal(14300, loaded.RecentFiles[0].SpanCount);
        Assert.Equal(TimeSpan.FromTicks(2561000), loaded.RecentFiles[0].Duration);
        Assert.Equal("baseline.json", loaded.RecentFiles[1].FileName);
    }

    [Fact]
    public void Store_CorruptFile_ReturnsDefaults()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(PrefsPath, "{ not json");
        var prefs = new ViewerPreferencesStore(PrefsPath).Load();
        Assert.Equal(ViewerSettings.Default, prefs.Settings);
        Assert.Empty(prefs.RecentFiles);
    }

    [Fact]
    public void RecordRecent_DeduplicatesAndMovesToFront()
    {
        var prefs = new ViewerPreferences();
        prefs.RecordRecent(Recent("a.json"));
        prefs.RecordRecent(Recent("b.json"));
        prefs.RecordRecent(Recent("A.JSON", spans: 99));

        Assert.Equal(2, prefs.RecentFiles.Count);
        Assert.Equal("A.JSON", prefs.RecentFiles[0].FileName);
        Assert.Equal(99, prefs.RecentFiles[0].SpanCount);
        Assert.Equal("b.json", prefs.RecentFiles[1].FileName);
    }

    [Fact]
    public void RecordRecent_TrimsToMaxRecentFiles()
    {
        var prefs = new ViewerPreferences();
        prefs.ApplySettings(ViewerSettings.Default with { MaxRecentFiles = 10 });
        for (var i = 0; i < 15; i++)
        {
            prefs.RecordRecent(Recent($"file-{i}.json"));
        }

        Assert.Equal(10, prefs.RecentFiles.Count);
        Assert.Equal("file-14.json", prefs.RecentFiles[0].FileName);
        Assert.Equal("file-5.json", prefs.RecentFiles[^1].FileName);
    }

    [Fact]
    public void ApplySettings_TrimsExistingRecentFiles()
    {
        var prefs = new ViewerPreferences();
        for (var i = 0; i < 30; i++)
        {
            prefs.RecordRecent(Recent($"file-{i}.json"));
        }

        Assert.Equal(20, prefs.RecentFiles.Count);
        prefs.ApplySettings(prefs.Settings with { MaxRecentFiles = 10 });
        Assert.Equal(10, prefs.RecentFiles.Count);
        Assert.Equal("file-29.json", prefs.RecentFiles[0].FileName);
    }

    [Fact]
    public void RemoveAndClearRecent()
    {
        var prefs = new ViewerPreferences();
        prefs.RecordRecent(Recent("a.json"));
        prefs.RecordRecent(Recent("b.json"));

        Assert.True(prefs.RemoveRecent(Path.Combine("C:", "captures", "A.JSON")));
        Assert.False(prefs.RemoveRecent("missing.json"));
        Assert.Single(prefs.RecentFiles);
        Assert.Equal("b.json", prefs.RecentFiles[0].FileName);

        prefs.ClearRecent();
        Assert.Empty(prefs.RecentFiles);
    }

    [Fact]
    public void RecentFile_DerivesFileNameAndFolder()
    {
        var entry = new RecentFile(Path.Combine("C:", "dev", "orders-api", "artifacts", "baseline-orders-dec19.json"), 1, 10, DateTimeOffset.UnixEpoch);
        Assert.Equal("baseline-orders-dec19.json", entry.FileName);
        Assert.Equal(Path.Combine("C:", "dev", "orders-api", "artifacts"), entry.Folder);
    }
}
