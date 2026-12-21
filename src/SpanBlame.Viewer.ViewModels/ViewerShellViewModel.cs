using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>
/// Application shell: document tabs, navigation between Start / run snapshots / Compare /
/// Settings, file loading with loading and error states, and shortcut dispatch.
/// </summary>
public sealed partial class ViewerShellViewModel : ObservableObject
{
    private readonly ViewerPreferencesStore _store;
    private readonly ISnapshotPicker _picker;
    private readonly IThemeService _theme;
    private readonly IClipboardService _clipboard;
    private readonly Lock _prefsGate = new();
    private readonly ViewerPreferences _preferences;
    private TabViewModel _activeTab;

    public ViewerShellViewModel(
        ViewerPreferencesStore store,
        ISnapshotPicker picker,
        IThemeService theme,
        IClipboardService clipboard)
    {
        _store = store;
        _picker = picker;
        _theme = theme;
        _clipboard = clipboard;
        _preferences = store.Load();
        Start = new StartViewModel(this);
        Compare = new CompareViewModel(this);
        Tabs = [Start, Compare];
        _activeTab = Start;
        _theme.Apply(_preferences.Settings.Theme);
    }

    /// <summary>Raised after preferences change so views can rebuild with the new theme or row height.</summary>
    public event EventHandler? SettingsChanged;

    public ViewerPreferences Preferences => _preferences;

    public ViewerSettings Settings => _preferences.Settings;

    public string PreferencesPath => _store.FilePath;

    public ObservableCollection<TabViewModel> Tabs { get; }

    public StartViewModel Start { get; }

    public CompareViewModel Compare { get; }

    public bool ConfirmingClearHistory { get; private set; }

    /// <summary>
    /// The selected document tab. Public setter so the tab strip's two-way selection binding can
    /// activate tabs on click; nulls from the list box (during tab removal) are ignored so
    /// <see cref="CloseTab"/> stays in control of picking the replacement active tab.
    /// </summary>
    public TabViewModel ActiveTab
    {
        get => _activeTab;
        set
        {
            // ReSharper disable once ConditionIsAlwaysTrueOrFalseAccordingToNullableAPIContract
            if (value is null || ReferenceEquals(_activeTab, value))
            {
                return;
            }

            _activeTab = value;
            OnPropertyChanged();
        }
    }

    public string ClearHistoryMessage
        => $"Remove all {_preferences.RecentFiles.Count} entries from recent snapshots? Files on disk will not be deleted.";

    public IReadOnlyList<RunDocument> GetOpenDocuments()
    {
        var documents = new List<RunDocument>();
        foreach (var tab in Tabs)
        {
            if (tab is RunTabViewModel { Document: { } document } && !documents.Contains(document))
            {
                documents.Add(document);
            }
        }

        return documents;
    }

    [RelayCommand]
    public async Task OpenFileAsync()
    {
        var path = await _picker.PickOneAsync();
        if (path is not null)
        {
            await OpenPathsAsync([path]);
        }
    }

    [RelayCommand]
    public async Task OpenCompareAsync()
    {
        var paths = await _picker.PickMultipleAsync();
        if (paths.Count > 0)
        {
            await OpenPathsAsync(paths);
        }
    }

    public async Task OpenPathsAsync(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        if (paths.Count == 1)
        {
            await OpenDocumentAsync(paths[0], activate: true);
            return;
        }

        // Two files: open both Run Explorer tabs in the background, then focus Compare with Baseline = file 1, Current = file 2.
        var tasks = paths.Take(2).Select(p => OpenDocumentAsync(p, activate: false)).ToArray();
        var results = await Task.WhenAll(tasks);
        var baseline = results[0]?.Document ?? Compare.Baseline;
        var current = results[1]?.Document ?? Compare.Current;
        if (baseline is not null || current is not null)
        {
            Compare.SetComparison(baseline, current);
            ShowCompare();
        }
        else
        {
            ShowTab((TabViewModel?)results[0] ?? results[1] ?? ActiveTab);
        }
    }

    public async Task<RunTabViewModel?> OpenDocumentAsync(string path, bool activate)
    {
        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        var existing = Tabs.OfType<RunTabViewModel>().FirstOrDefault(t =>
            t.Document is not null && string.Equals(t.Path, fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (activate)
            {
                ShowTab(existing);
            }

            return existing;
        }

        var runTab = new RunTabViewModel(this, fullPath);
        InsertDocumentTab(runTab);
        if (activate)
        {
            ShowTab(runTab);
        }

        SnapshotLoadResult result;
        try
        {
            result = await SnapshotLoader.LoadFileAsync(fullPath, runTab.LoadToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        finally
        {
            runTab.Dispose();
        }

        if (runTab.IsCancelled || !Tabs.Contains(runTab))
        {
            return null;
        }

        if (!result.IsSuccess)
        {
            runTab.SetError(result.ErrorMessage ?? $"Cannot open {runTab.FileName}.");
            return runTab;
        }

        var document = new RunDocument(fullPath, result.Snapshot!);
        runTab.SetDocument(document, new RunExplorerViewModel(this, runTab, document, _clipboard));
        Compare.RefreshDocuments();
        RecordRecent(document);
        return runTab;
    }

    public async Task OpenRecentForCompareAsync(string path)
    {
        var result = await OpenDocumentAsync(path, activate: false);
        if (result?.Document is null)
        {
            return;
        }

        var document = result.Document;
        var baseline = Compare.Baseline;
        var current = Compare.Current;
        if (baseline is null || ReferenceEquals(baseline, document))
        {
            baseline = document;
        }
        else
        {
            current = document;
        }

        if (ReferenceEquals(baseline, current))
        {
            current = null;
        }

        Compare.SetComparison(baseline, current);
        ShowCompare();
    }

    public async Task ChooseCompareSlotAsync(bool baselineSlot)
    {
        var path = await _picker.PickOneAsync();
        if (path is null)
        {
            return;
        }

        var result = await OpenDocumentAsync(path, activate: false);
        if (result?.Document is null)
        {
            return;
        }

        if (baselineSlot)
        {
            Compare.SetComparison(result.Document, Compare.Current);
        }
        else
        {
            Compare.SetComparison(Compare.Baseline, result.Document);
        }

        ShowCompare();
    }

    public void CompareWithDocument(RunDocument document)
    {
        if (ReferenceEquals(Compare.Baseline, document))
        {
            ShowCompare();
            return;
        }

        var baseline = Compare.Baseline;
        var current = Compare.Current;
        if (ReferenceEquals(current, document))
        {
            current = baseline;
        }

        baseline = document;
        if (ReferenceEquals(current, document))
        {
            current = null;
        }

        Compare.SetComparison(baseline, current);
        ShowCompare();
    }

    public void JumpToExplorer(RunDocument document, string query)
    {
        var tab = Tabs.OfType<RunTabViewModel>().FirstOrDefault(t => ReferenceEquals(t.Document, document));
        if (tab is null)
        {
            _ = OpenAndFilterAsync(document.Path, query);
            return;
        }

        tab.Explorer?.ApplyJump(query);
        ShowTab(tab);
    }

    public void RemoveRecent(string path)
    {
        lock (_prefsGate)
        {
            if (_preferences.RemoveRecent(path))
            {
                _store.Save(_preferences);
                RefreshRecentViews();
            }
        }
    }

    public void BeginClearHistory()
    {
        ConfirmingClearHistory = true;
        Start.ConfirmingClearHistory = true;
        SettingsIfOpen()?.SetConfirmingClearHistory(true);
    }

    public void CancelClearHistory()
    {
        ConfirmingClearHistory = false;
        Start.ConfirmingClearHistory = false;
        SettingsIfOpen()?.SetConfirmingClearHistory(false);
    }

    public void ClearRecentFiles()
    {
        lock (_prefsGate)
        {
            _preferences.ClearRecent();
            _store.Save(_preferences);
            ConfirmingClearHistory = false;
            Start.ConfirmingClearHistory = false;
            SettingsIfOpen()?.SetConfirmingClearHistory(false);
            RefreshRecentViews();
        }
    }

    public void UpdateSettings(ViewerSettings settings)
    {
        lock (_prefsGate)
        {
            _preferences.ApplySettings(settings);
            _store.Save(_preferences);
        }

        _theme.Apply(_preferences.Settings.Theme);
        foreach (var tab in Tabs)
        {
            tab.ApplySettings(_preferences.Settings);
        }

        lock (_prefsGate)
        {
            RefreshRecentViews();
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    public void ShowSettings()
    {
        var tab = Tabs.OfType<SettingsViewModel>().FirstOrDefault();
        if (tab is null)
        {
            tab = new SettingsViewModel(this);
            Tabs.Add(tab);
        }

        ShowTab(tab);
    }

    public void ShowCompare() => ShowTab(Compare);

    public void ShowTab(TabViewModel tab) => ActiveTab = tab;

    public void CloseTab(TabViewModel tab)
    {
        if (!tab.Closeable)
        {
            return;
        }

        var index = Tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        Tabs.RemoveAt(index);
        if (tab is RunTabViewModel run)
        {
            run.Cancel();
            Compare.RefreshDocuments();
        }

        if (ReferenceEquals(ActiveTab, tab))
        {
            ActiveTab = Tabs[Math.Min(index, Tabs.Count - 1)];
        }
    }

    public void CycleTab(int delta)
    {
        if (Tabs.Count == 0)
        {
            return;
        }

        var index = Tabs.IndexOf(ActiveTab);
        var next = (((index + delta) % Tabs.Count) + Tabs.Count) % Tabs.Count;
        ShowTab(Tabs[next]);
    }

    public void ActivateTabIndex(int index)
    {
        if (index >= 0 && index < Tabs.Count)
        {
            ShowTab(Tabs[index]);
        }
    }

    public bool HandleShortcut(ShortcutKind kind)
        => (ActiveTab as IShortcutTarget)?.HandleShortcut(kind) ?? false;

    [RelayCommand]
    private void CloseActiveTab() => CloseTab(ActiveTab);

    private SettingsViewModel? SettingsIfOpen() => Tabs.OfType<SettingsViewModel>().FirstOrDefault();

    private void InsertDocumentTab(TabViewModel tab)
    {
        var compareIndex = Tabs.IndexOf(Compare);
        if (compareIndex < 0)
        {
            Tabs.Add(tab);
        }
        else
        {
            Tabs.Insert(compareIndex, tab);
        }
    }

    private async Task OpenAndFilterAsync(string path, string query)
    {
        var result = await OpenDocumentAsync(path, activate: false);
        if (result?.Document is not null)
        {
            JumpToExplorer(result.Document, query);
        }
    }

    private void RecordRecent(RunDocument document)
    {
        var captured = DateTimeOffset.Now;
        try
        {
            var write = File.GetLastWriteTime(document.Path);
            if (write != DateTime.MinValue)
            {
                captured = new DateTimeOffset(write);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
        }

        var summary = document.Analysis.Summary;
        lock (_prefsGate)
        {
            _preferences.RecordRecent(new RecentFile(document.Path, summary.SpanCount, summary.TotalDuration.Ticks, captured));
            _store.Save(_preferences);
            RefreshRecentViews();
        }
    }

    private void RefreshRecentViews()
    {
        Start.RefreshRecent();
        SettingsIfOpen()?.RefreshFromPreferences();
    }
}
