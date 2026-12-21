using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>Settings: appearance, number formatting, and recent-file history.</summary>
public sealed partial class SettingsViewModel : TabViewModel
{
    private static readonly int[] _recentOptions = [.. ViewerSettings.RecentHistoryOptions];

    private readonly ViewerShellViewModel _shell;
    private bool _syncing;

    public SettingsViewModel(ViewerShellViewModel shell)
        : base(TabKind.Settings, "Settings", TabIcon.Settings, closeable: true)
    {
        _shell = shell;
        RefreshFromPreferences();
    }

    public IReadOnlyList<string> ThemeOptions { get; } = ["System", "Light", "Dark"];

    public IReadOnlyList<string> DensityOptions { get; } = ["Compact (26 px)", "Comfortable (32 px)"];

    public IReadOnlyList<string> ByteUnitOptions { get; } = ["Decimal (KB / MB)", "Binary (KiB / MiB)"];

    public IReadOnlyList<string> DurationOptions { get; } = ["Auto (ms / s)", "Always milliseconds (ms)"];

    public IReadOnlyList<string> HistoryOptions { get; } = [.. _recentOptions.Select(static o => o.ToString(CultureInfo.InvariantCulture))];

    public string PreferencesPathText => $"Stored locally in {_shell.PreferencesPath}.";

    public bool CanClearHistory => _shell.Preferences.RecentFiles.Count > 0;

    public string ConfirmMessage => _shell.ClearHistoryMessage;

    [ObservableProperty]
    private bool _confirmingClearHistory;

    [ObservableProperty]
    private int _themeIndex;

    [ObservableProperty]
    private int _densityIndex;

    [ObservableProperty]
    private int _bytesIndex;

    [ObservableProperty]
    private int _durationIndex;

    [ObservableProperty]
    private int _historyIndex;

    public override void ApplySettings(ViewerSettings settings) => RefreshFromPreferences();

    internal void SetConfirmingClearHistory(bool confirming)
    {
        ConfirmingClearHistory = confirming;
        OnPropertyChanged(nameof(ConfirmMessage));
    }

    internal void RefreshFromPreferences()
    {
        _syncing = true;
        try
        {
            var settings = _shell.Settings;
            ThemeIndex = (int)settings.Theme;
            DensityIndex = (int)settings.Density;
            BytesIndex = (int)settings.Bytes;
            DurationIndex = (int)settings.Duration;
            var recentIndex = Array.IndexOf(_recentOptions, settings.MaxRecentFiles);
            HistoryIndex = recentIndex >= 0
                ? recentIndex
                : Array.IndexOf(_recentOptions, ViewerSettings.DefaultMaxRecentFiles);
        }
        finally
        {
            _syncing = false;
        }

        OnPropertyChanged(nameof(CanClearHistory));
        OnPropertyChanged(nameof(ConfirmMessage));
        OnPropertyChanged(nameof(PreferencesPathText));
    }

    [RelayCommand]
    private void BeginClearHistory() => _shell.BeginClearHistory();

    [RelayCommand]
    private void ClearHistory() => _shell.ClearRecentFiles();

    [RelayCommand]
    private void CancelClearHistory() => _shell.CancelClearHistory();

    partial void OnThemeIndexChanged(int value)
    {
        if (!_syncing && value >= 0 && value < ThemeOptions.Count)
        {
            _shell.UpdateSettings(_shell.Settings with { Theme = (ThemePreference)value });
        }
    }

    partial void OnDensityIndexChanged(int value)
    {
        if (!_syncing && value >= 0 && value < DensityOptions.Count)
        {
            _shell.UpdateSettings(_shell.Settings with { Density = (RowDensity)value });
        }
    }

    partial void OnBytesIndexChanged(int value)
    {
        if (!_syncing && value >= 0 && value < ByteUnitOptions.Count)
        {
            _shell.UpdateSettings(_shell.Settings with { Bytes = (ByteUnits)value });
        }
    }

    partial void OnDurationIndexChanged(int value)
    {
        if (!_syncing && value >= 0 && value < DurationOptions.Count)
        {
            _shell.UpdateSettings(_shell.Settings with { Duration = (DurationFormat)value });
        }
    }

    partial void OnHistoryIndexChanged(int value)
    {
        if (!_syncing && value >= 0 && value < _recentOptions.Length)
        {
            _shell.UpdateSettings(_shell.Settings with { MaxRecentFiles = _recentOptions[value] });
        }
    }
}
