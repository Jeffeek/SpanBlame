using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>Open / Start screen: dropzone actions, recent snapshots, and clear-history confirmation.</summary>
public sealed partial class StartViewModel : TabViewModel
{
    private readonly ViewerShellViewModel _shell;

    public StartViewModel(ViewerShellViewModel shell)
        : base(TabKind.Start, "Start", TabIcon.Home, closeable: false)
    {
        _shell = shell;
        RefreshRecent();
    }

    public System.Collections.ObjectModel.ObservableCollection<RecentFileViewModel> RecentFiles { get; } = [];

    public string RecentCountText => $"{RecentFiles.Count} files";

    public bool HasRecentFiles => RecentFiles.Count > 0;

    public bool IsRecentEmpty => RecentFiles.Count == 0;

    public bool ShowClearLink => HasRecentFiles && !ConfirmingClearHistory;

    public string ConfirmMessage => _shell.ClearHistoryMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowClearLink))]
    private bool _confirmingClearHistory;

    public Task OpenPathsAsync(IReadOnlyList<string> paths) => _shell.OpenPathsAsync(paths);

    public override void ApplySettings(ViewerSettings settings) => RefreshRecent();

    internal void RefreshRecent()
    {
        RecentFiles.Clear();
        foreach (var entry in _shell.Preferences.RecentFiles)
        {
            RecentFiles.Add(new RecentFileViewModel(entry, _shell.Settings, _shell));
        }

        OnPropertyChanged(nameof(RecentCountText));
        OnPropertyChanged(nameof(HasRecentFiles));
        OnPropertyChanged(nameof(IsRecentEmpty));
        OnPropertyChanged(nameof(ShowClearLink));
        OnPropertyChanged(nameof(ConfirmMessage));
    }

    [RelayCommand]
    private Task OpenFileAsync() => _shell.OpenFileAsync();

    [RelayCommand]
    private Task OpenCompareAsync() => _shell.OpenCompareAsync();

    [RelayCommand]
    private void BeginClearHistory() => _shell.BeginClearHistory();

    [RelayCommand]
    private void ClearHistory() => _shell.ClearRecentFiles();

    [RelayCommand]
    private void CancelClearHistory() => _shell.CancelClearHistory();
}

/// <summary>One row in the recent snapshots table.</summary>
public sealed class RecentFileViewModel
{
    public RecentFileViewModel(RecentFile entry, ViewerSettings settings, ViewerShellViewModel shell)
    {
        Path = entry.Path;
        FileName = entry.FileName;
        Folder = entry.Folder;
        IsMissing = !File.Exists(entry.Path);
        SpansText = IsMissing ? "—" : ValueFormatter.FormatCount(entry.SpanCount);
        DurationText = IsMissing ? "—" : ValueFormatter.FormatDuration(entry.Duration, settings.Duration);
        CapturedText = ValueFormatter.FormatCaptured(entry.CapturedAt, DateTimeOffset.Now);
        OpenCommand = new AsyncRelayCommand(() => shell.OpenPathsAsync([entry.Path]));
        DiffCommand = new AsyncRelayCommand(() => shell.OpenRecentForCompareAsync(entry.Path));
        RemoveCommand = new RelayCommand(() => shell.RemoveRecent(entry.Path));
    }

    public string Path { get; }

    public string FileName { get; }

    public string Folder { get; }

    public bool IsMissing { get; }

    public bool IsPresent => !IsMissing;

    public string Subtitle => IsMissing ? "File not found on disk" : Folder;

    public string SpansText { get; }

    public string DurationText { get; }

    public string CapturedText { get; }

    public IAsyncRelayCommand OpenCommand { get; }

    public IAsyncRelayCommand DiffCommand { get; }

    public IRelayCommand RemoveCommand { get; }
}
