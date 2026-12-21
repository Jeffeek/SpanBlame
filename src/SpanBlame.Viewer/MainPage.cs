using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

public enum ShortcutKind
{
    FocusSearch,
    ToggleInspector,
    Clear,
    ZoomIn,
    ZoomOut,
    Fit,
    SelectPrevious,
    SelectNext,
}

public interface IShortcutTarget
{
    bool HandleShortcut(ShortcutKind kind);
}

/// <summary>
/// Application shell: document tab strip, navigation between Start / run snapshots / Compare /
/// Settings, file loading with loading and error states, and keyboard shortcuts.
/// </summary>
public sealed class MainPage : UserControl
{
    private readonly ViewerState _state;
    private readonly List<TabEntry> _tabs = [];
    private readonly CompareState _compare = new();
    private TabEntry _activeTab;
    private Grid _headerHost = null!;
    private ContentControl _contentHost = null!;
    private IShortcutTarget? _shortcutTarget;
    private bool _rebuildScheduled;
    private bool _confirmingClearHistory;

    public MainPage(ViewerState state)
    {
        _state = state;
        _tabs.Add(new TabEntry { Kind = TabKind.Start, Title = "Start", IconGlyph = Icons.Home });
        _tabs.Add(new TabEntry { Kind = TabKind.Compare, Title = "Compare", IconGlyph = Icons.CompareArrows, State = _compare });
        _activeTab = _tabs[0];
        if (Application.Current is { } app)
        {
            app.ActualThemeVariantChanged += (_, _) => RequestRebuild();
        }

        BuildShell();
    }

    public ViewerSettings Settings => _state.Preferences.Settings;

    public string PreferencesPath => _state.Store.FilePath;

    public IReadOnlyList<RecentFile> RecentFiles => _state.Preferences.RecentFiles;

    public bool ConfirmingClearHistory => _confirmingClearHistory;

    public IReadOnlyList<RunDocument> GetOpenDocuments()
    {
        var documents = new List<RunDocument>();
        foreach (var tab in _tabs)
        {
            if (tab.Kind == TabKind.Run && tab.State is RunTabState { Document: not null } run && !documents.Contains(run.Document))
            {
                documents.Add(run.Document);
            }
        }

        return documents;
    }

    public async Task OpenFilePickerAsync()
    {
        var path = await FilePickers.PickOneAsync(TopLevel.GetTopLevel(this));
        if (path is not null)
        {
            await OpenPathsAsync(new[] { path });
        }
    }

    public async Task OpenComparePickerAsync()
    {
        var paths = await FilePickers.PickMultipleAsync(TopLevel.GetTopLevel(this));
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
        var first = results[0];
        var second = results[1];
        if (first?.Document is not null)
        {
            _compare.Baseline = first.Document;
        }

        if (second?.Document is not null)
        {
            _compare.Current = second.Document;
        }

        if (_compare.Baseline is not null || _compare.Current is not null)
        {
            ResetCompareResult();
            ShowCompare();
        }
        else
        {
            ShowTab(first?.Tab ?? second?.Tab ?? _activeTab);
        }
    }

    public async Task<OpenResult?> OpenDocumentAsync(string path, bool activate)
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

        var existing = _tabs.FirstOrDefault(t => t.Kind == TabKind.Run
            && t.State is RunTabState { Document: not null } s
            && string.Equals(s.Path, fullPath, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            if (activate)
            {
                ShowTab(existing);
            }

            return new OpenResult(existing, ((RunTabState)existing.State!).Document);
        }

        var runTab = new RunTabState
        {
            Path = fullPath,
            FileName = Path.GetFileName(fullPath),
            Loading = true,
            LoadCts = new CancellationTokenSource(),
        };
        try
        {
            runTab.FileSizeBytes = new FileInfo(fullPath).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        var tab = new TabEntry { Kind = TabKind.Run, Title = runTab.FileName, Closeable = true, State = runTab };
        InsertDocumentTab(tab);
        if (activate)
        {
            ShowTab(tab);
        }
        else
        {
            RebuildHeader();
        }

        SnapshotLoadResult result;
        try
        {
            result = await SnapshotLoader.LoadFileAsync(fullPath, runTab.LoadCts.Token);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        if (runTab.LoadCts.IsCancellationRequested || !_tabs.Contains(tab))
        {
            return null;
        }

        if (!result.IsSuccess)
        {
            runTab.Loading = false;
            runTab.ErrorMessage = result.ErrorMessage;
            tab.Content = null;
            RefreshTab(tab);
            return new OpenResult(tab, null);
        }

        var document = new RunDocument(fullPath, result.Snapshot!);
        runTab.Document = document;
        runTab.Explorer = new RunExplorerState(document.Analysis);
        runTab.Loading = false;
        tab.Content = null;
        InvalidateComparePickers();
        RecordRecent(document);
        RefreshTab(tab);
        return new OpenResult(tab, document);
    }

    private void InvalidateComparePickers()
    {
        var compare = _tabs.FirstOrDefault(t => t.Kind == TabKind.Compare);
        if (compare is not null && !ReferenceEquals(compare, _activeTab))
        {
            compare.Content = null;
        }
    }

    public async Task OpenRecentForCompareAsync(string path)
    {
        var result = await OpenDocumentAsync(path, activate: false);
        if (result?.Document is null)
        {
            return;
        }

        var document = result.Document;
        if (_compare.Baseline is null || ReferenceEquals(_compare.Baseline, document))
        {
            _compare.Baseline = document;
        }
        else
        {
            _compare.Current = document;
        }

        if (ReferenceEquals(_compare.Baseline, _compare.Current))
        {
            _compare.Current = null;
        }

        ResetCompareResult();
        ShowCompare();
    }

    public async Task ChooseCompareSlotAsync(bool baselineSlot)
    {
        var path = await FilePickers.PickOneAsync(TopLevel.GetTopLevel(this));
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
            _compare.Baseline = result.Document;
        }
        else
        {
            _compare.Current = result.Document;
        }

        ResetCompareResult();
        ShowCompare();
    }

    public void CompareWithDocument(RunDocument document)
    {
        if (ReferenceEquals(_compare.Baseline, document))
        {
            ShowCompare();
            return;
        }

        if (ReferenceEquals(_compare.Current, document))
        {
            _compare.Current = _compare.Baseline;
        }

        _compare.Baseline = document;
        if (ReferenceEquals(_compare.Current, document))
        {
            _compare.Current = null;
        }

        ResetCompareResult();
        ShowCompare();
    }

    public void JumpToExplorer(RunDocument document, string query)
    {
        var tab = _tabs.FirstOrDefault(t => t.Kind == TabKind.Run && t.State is RunTabState s && ReferenceEquals(s.Document, document));
        if (tab is null)
        {
            _ = OpenAndFilterAsync(document.Path, query);
            return;
        }

        var run = (RunTabState)tab.State!;
        var explorer = run.Explorer!;
        explorer.ClearFilters();
        explorer.Query = query;
        explorer.Recompute(document.Analysis);
        explorer.SelectedSpanId = explorer.View.Spans.Count > 0 ? explorer.View.Spans[0].Id : null;
        tab.Content = null;
        ShowTab(tab);
    }

    public void RemoveRecent(string path)
    {
        if (_state.Preferences.RemoveRecent(path))
        {
            _state.SavePreferences();
            InvalidateTabViews();
        }
    }

    public void BeginClearHistory()
    {
        _confirmingClearHistory = true;
        InvalidateTabViews();
    }

    public void CancelClearHistory()
    {
        _confirmingClearHistory = false;
        InvalidateTabViews();
    }

    public void ClearRecentFiles()
    {
        _state.Preferences.ClearRecent();
        _state.SavePreferences();
        _confirmingClearHistory = false;
        InvalidateTabViews();
    }

    public void UpdateSettings(ViewerSettings settings)
    {
        _state.Preferences.ApplySettings(settings);
        _state.SavePreferences();
        App.ApplyThemePreference(_state.Preferences.Settings.Theme);
        RequestRebuild();
    }

    public void ShowSettings()
    {
        var tab = _tabs.FirstOrDefault(t => t.Kind == TabKind.Settings);
        if (tab is null)
        {
            tab = new TabEntry { Kind = TabKind.Settings, Title = "Settings", IconGlyph = Icons.Settings, Closeable = true };
            _tabs.Add(tab);
        }

        ShowTab(tab);
    }

    public void ShowCompare()
    {
        var tab = CompareTab;
        tab.Content = null;
        ShowTab(tab);
    }

    public void ShowTab(TabEntry tab)
    {
        _activeTab = tab;
        tab.Content ??= BuildContent(tab);
        _contentHost.Content = tab.Content;
        _shortcutTarget = tab.Content as IShortcutTarget;
        RebuildHeader();
    }

    public void CloseRunTab(RunTabState state)
    {
        var tab = _tabs.FirstOrDefault(t => ReferenceEquals(t.State, state));
        if (tab is not null)
        {
            CloseTab(tab);
        }
    }

    public void CloseTab(TabEntry tab)
    {
        if (!tab.Closeable)
        {
            return;
        }

        var index = _tabs.IndexOf(tab);
        if (index < 0)
        {
            return;
        }

        _tabs.RemoveAt(index);
        if (tab.State is RunTabState run)
        {
            run.LoadCts?.Cancel();
        }

        if (ReferenceEquals(_activeTab, tab))
        {
            ShowTab(_tabs[Math.Min(index, _tabs.Count - 1)]);
        }
        else
        {
            RebuildHeader();
        }
    }

    public void RequestRebuild()
    {
        if (_rebuildScheduled)
        {
            return;
        }

        _rebuildScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            _rebuildScheduled = false;
            RebuildAll();
        });
    }

    public void HandleKey(KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (mods.HasFlag(KeyModifiers.Control))
        {
            if (e.Key == Key.O)
            {
                e.Handled = true;
                if (mods.HasFlag(KeyModifiers.Shift))
                {
                    _ = OpenComparePickerAsync();
                }
                else
                {
                    _ = OpenFilePickerAsync();
                }

                return;
            }

            if (e.Key == Key.F)
            {
                e.Handled = true;
                _shortcutTarget?.HandleShortcut(ShortcutKind.FocusSearch);
                return;
            }

            if (e.Key == Key.I)
            {
                e.Handled = true;
                _shortcutTarget?.HandleShortcut(ShortcutKind.ToggleInspector);
                return;
            }

            if (e.Key == Key.W)
            {
                e.Handled = true;
                CloseTab(_activeTab);
                return;
            }

            if (e.Key == Key.Tab)
            {
                e.Handled = true;
                CycleTab(mods.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                return;
            }

            if (e.Key == Key.OemComma)
            {
                e.Handled = true;
                ShowSettings();
                return;
            }

            var keyCode = (int)e.Key;
            if (keyCode >= (int)Key.D1 && keyCode <= (int)Key.D9)
            {
                e.Handled = true;
                ActivateTabIndex(keyCode - (int)Key.D1);
                return;
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_confirmingClearHistory)
            {
                CancelClearHistory();
            }
            else
            {
                _shortcutTarget?.HandleShortcut(ShortcutKind.Clear);
            }

            return;
        }

        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        if (focused is TextBox or ComboBox)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Add:
            case Key.OemPlus:
                e.Handled = true;
                _shortcutTarget?.HandleShortcut(ShortcutKind.ZoomIn);
                break;
            case Key.Subtract:
            case Key.OemMinus:
                e.Handled = true;
                _shortcutTarget?.HandleShortcut(ShortcutKind.ZoomOut);
                break;
            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                _shortcutTarget?.HandleShortcut(ShortcutKind.Fit);
                break;
            case Key.Up:
                if (_activeTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _shortcutTarget?.HandleShortcut(ShortcutKind.SelectPrevious);
                }

                break;
            case Key.Down:
                if (_activeTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _shortcutTarget?.HandleShortcut(ShortcutKind.SelectNext);
                }

                break;
        }
    }

    private TabEntry CompareTab => _tabs.First(t => t.Kind == TabKind.Compare);

    private void ResetCompareResult()
    {
        _compare.Version++;
        _compare.Rows = [];
        _compare.SelectedIdentity = null;
        _compare.Computing = false;
        CompareTab.Content = null;
    }

    private async Task OpenAndFilterAsync(string path, string query)
    {
        var result = await OpenDocumentAsync(path, activate: false);
        if (result?.Document is not null)
        {
            JumpToExplorer(result.Document, query);
        }
    }

    private void InsertDocumentTab(TabEntry tab)
    {
        var compareIndex = _tabs.FindIndex(t => t.Kind == TabKind.Compare);
        if (compareIndex < 0)
        {
            _tabs.Add(tab);
        }
        else
        {
            _tabs.Insert(compareIndex, tab);
        }
    }

    private void RefreshTab(TabEntry tab)
    {
        if (ReferenceEquals(_activeTab, tab))
        {
            ShowTab(tab);
        }
        else
        {
            RebuildHeader();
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
        _state.Preferences.RecordRecent(new RecentFile(document.Path, summary.SpanCount, summary.TotalDuration.Ticks, captured));
        _state.SavePreferences();

        var start = _tabs.FirstOrDefault(t => t.Kind == TabKind.Start);
        if (start is null)
        {
            return;
        }

        start.Content = null;
        if (ReferenceEquals(start, _activeTab))
        {
            ShowTab(start);
        }
    }

    private void InvalidateTabViews()
    {
        foreach (var tab in _tabs)
        {
            tab.Content = null;
        }

        ShowTab(_activeTab);
    }

    private void RebuildAll()
    {
        foreach (var tab in _tabs)
        {
            tab.Content = null;
        }

        BuildShell();
    }

    private void BuildShell()
    {
        var p = Palette.Current;
        var root = new Grid
        {
            RowDefinitions = Ui.Rows(Metrics.Px(Metrics.TabBarHeight), Metrics.Px(1), Metrics.Star),
            Background = Ui.Brush(p.Surface),
        };
        _headerHost = new Grid();
        _contentHost = new ContentControl();
        root.Put(_headerHost, 0, 0);
        root.Put(Ui.Hairline(p.OutlineVariant), 0, 1);
        root.Put(_contentHost, 0, 2);
        Content = root;
        RebuildHeader();
        ShowTab(_activeTab);
    }

    private void RebuildHeader()
    {
        var p = Palette.Current;
        _headerHost.Children.Clear();
        _headerHost.Background = Ui.Brush(p.SurfaceContainer);
        _headerHost.ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star, Metrics.Auto);

        // Brand
        var brand = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Px(1)),
            ColumnSpacing = 8,
        };
        brand.Put(Ui.Icon(Icons.Analytics, 16, p.Primary), 0, 0);
        brand.Put(Ui.Label("SpanBlame.Viewer", Type.HeadlineSm, p.OnSurface), 1, 0);
        brand.Put(Ui.VHairline(p.OutlineVariant), 2, 0);
        _headerHost.Put(new Border { Background = Ui.Brush(p.SurfaceContainer), Padding = new Thickness(12, 0, 0, 0), Child = brand }, 0, 0);

        // Tabs
        var tabStrip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0, VerticalAlignment = VerticalAlignment.Stretch };
        foreach (var tab in _tabs)
        {
            tabStrip.Children.Add(BuildTabView(tab, p));
        }

        var tabsScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = tabStrip,
        };
        _headerHost.Put(tabsScroll, 1, 0);

        // Right cluster
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
        };
        var offline = Ui.Label("Offline · Read-only", Type.MonoSm, p.OnSurfaceVariant);
        offline.Margin = new Thickness(0, 0, 4, 0);
        right.Children.Add(offline);
        right.Children.Add(Ui.IconButton(Icons.Settings, "Settings (Ctrl+,)", ShowSettings, p.OnSurfaceVariant, Colors.Transparent));
        _headerHost.Put(right, 2, 0);
    }

    private Grid BuildTabView(TabEntry tab, Palette p)
    {
        var active = ReferenceEquals(tab, _activeTab);
        var inner = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Auto),
            ColumnSpacing = 8,
        };
        var column = 0;
        if (tab.IconGlyph is not null)
        {
            inner.Put(Ui.Icon(tab.IconGlyph, 15, active ? p.Primary : p.OnSurfaceVariant), column++, 0);
        }

        var titleStyle = tab.Kind == TabKind.Run ? Type.MonoSm : Type.LabelMd;
        inner.Put(Ui.Label(tab.Title, titleStyle, active ? p.OnSurface : p.OnSurfaceVariant), column++, 0);

        if (tab.Closeable)
        {
            var close = Ui.Icon(Icons.Close, 13, p.OnSurfaceVariant);
            close.Margin = new Thickness(2, 0, 0, 0);
            Ui.Clickable(close, () => CloseTab(tab));
            inner.Put(close, column, 0);
        }

        var tabBody = new Grid { Height = Metrics.TabBarHeight };
        tabBody.Children.Add(new Border
        {
            Background = Ui.Brush(active ? p.Surface : p.SurfaceContainer),
            Padding = new Thickness(12, 0),
            Child = inner,
        });
        if (active)
        {
            tabBody.Children.Add(new Border
            {
                Height = 2,
                Background = Ui.Brush(p.Primary),
                VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Stretch,
            });
        }

        var container = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Px(1)),
            Height = Metrics.TabBarHeight,
        };
        container.Put(tabBody, 0, 0);
        container.Put(Ui.VHairline(p.OutlineVariant), 1, 0);
        Ui.Clickable(tabBody, () => ShowTab(tab));
        return container;
    }

    private Control BuildContent(TabEntry tab)
    {
        var p = Palette.Current;
        var settings = _state.Preferences.Settings;
        return tab.Kind switch
        {
            TabKind.Start => new StartView(this, p, settings),
            TabKind.Run => BuildRunContent(tab, (RunTabState)tab.State!),
            TabKind.Compare => new CompareView(this, _compare, p, settings),
            TabKind.Settings => new SettingsView(this, p, settings),
            _ => new Grid(),
        };
    }

    private Control BuildRunContent(TabEntry tab, RunTabState runTab)
    {
        if (runTab.Loading)
        {
            return BuildLoadingView(tab, runTab);
        }

        if (runTab.ErrorMessage is not null)
        {
            return BuildErrorView(tab, runTab);
        }

        if (runTab.Document is not null && runTab.Explorer is not null)
        {
            return new RunExplorerView(this, runTab, Palette.Current, _state.Preferences.Settings);
        }

        return new Grid();
    }

    private Grid BuildLoadingView(TabEntry tab, RunTabState runTab)
    {
        var p = Palette.Current;
        var size = runTab.FileSizeBytes > 0 ? $" ({ValueFormatter.FormatFileSize(runTab.FileSizeBytes)})" : string.Empty;
        var stack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(Ui.Label($"Reading {runTab.FileName}{size}…", Type.BodySm, p.OnSurface));
        stack.Children.Add(new ProgressBar
        {
            IsIndeterminate = true,
            Width = 140,
            Height = 4,
            Foreground = Ui.Brush(p.Primary),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var cancel = Ui.SecondaryButton("Cancel", () => CancelLoad(tab, runTab), p);
        cancel.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(cancel);
        var grid = new Grid { Background = Ui.Brush(p.Surface) };
        grid.Children.Add(stack);
        return grid;
    }

    private Grid BuildErrorView(TabEntry tab, RunTabState runTab)
    {
        var p = Palette.Current;
        var stack = new StackPanel { Spacing = 16, Margin = new Thickness(24) };
        stack.Children.Add(Ui.Banner(true, runTab.ErrorMessage ?? $"Cannot open {runTab.FileName}.", "Open another", () => _ = OpenFilePickerAsync(), p));
        stack.Children.Add(Ui.SecondaryButton("Close tab", () => CloseTab(tab), p));
        var grid = new Grid { Background = Ui.Brush(p.Surface) };
        grid.Children.Add(stack);
        return grid;
    }

    private void CancelLoad(TabEntry tab, RunTabState runTab)
    {
        runTab.LoadCts?.Cancel();
        CloseTab(tab);
    }

    private void CycleTab(int delta)
    {
        if (_tabs.Count == 0)
        {
            return;
        }

        var index = _tabs.IndexOf(_activeTab);
        var next = (((index + delta) % _tabs.Count) + _tabs.Count) % _tabs.Count;
        ShowTab(_tabs[next]);
    }

    private void ActivateTabIndex(int index)
    {
        if (index >= 0 && index < _tabs.Count)
        {
            ShowTab(_tabs[index]);
        }
    }
}

public sealed record OpenResult(TabEntry Tab, RunDocument? Document);
