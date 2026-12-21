using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer.Tests;

public sealed class ViewerViewModelTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SpanBlame.Viewer.Tests", Guid.NewGuid().ToString("N"));
    private readonly FakePicker _picker = new();
    private readonly FakeTheme _theme = new();
    private readonly FakeClipboard _clipboard = new();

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

    private ViewerShellViewModel CreateShell()
        => new(new ViewerPreferencesStore(PrefsPath), _picker, _theme, _clipboard);

    private static TestSnapshots.SpanSpec Span(
        long id,
        long parent,
        string name,
        long start,
        long duration,
        long allocated = 0,
        long cpu = 0,
        string source = "Web",
        string kind = "Server",
        string? traceId = null)
        => new(id, parent, name, source, kind, start, start + duration, duration, allocated, cpu, traceId);

    private string WriteSnapshot(string name, params TestSnapshots.SpanSpec[] spans)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, TestSnapshots.Create(spans).ToJson());
        return path;
    }

    private string WriteOrders(string name, long dbDuration, long dbAllocated = 2000, string? traceId = null)
    {
        return WriteSnapshot(
            name,
            Span(1, 0, "GET /orders", 0, 154200, allocated: 300000, cpu: 30000),
            Span(2, 1, "db.query", 31800, dbDuration, allocated: dbAllocated, cpu: 20000, source: "Npgsql", kind: "Client", traceId: traceId),
            Span(3, 1, "serialize.json", 134000, 13700, allocated: 40000, cpu: 8000, kind: "Internal"));
    }

    [Fact]
    public void Shell_StartsWithStartAndCompareTabs_AndAppliesPersistedTheme()
    {
        var store = new ViewerPreferencesStore(PrefsPath);
        var prefs = new ViewerPreferences();
        prefs.ApplySettings(ViewerSettings.Default with { Theme = ThemePreference.Dark });
        store.Save(prefs);

        var shell = CreateShell();

        Assert.Equal(2, shell.Tabs.Count);
        Assert.Same(shell.Start, shell.Tabs[0]);
        Assert.Same(shell.Compare, shell.Tabs[1]);
        Assert.Same(shell.Start, shell.ActiveTab);
        Assert.Equal(TabKind.Start, shell.Start.Kind);
        Assert.Equal(TabIcon.Home, shell.Start.Icon);
        Assert.False(shell.Start.Closeable);
        Assert.Equal(ThemePreference.Dark, _theme.Applied);
    }

    [Fact]
    public async Task OpenPaths_SingleFile_LoadsRunTabRecordsRecentAndUpdatesCompareDocs()
    {
        var shell = CreateShell();
        var path = WriteOrders("baseline.json", 101400);

        await shell.OpenPathsAsync([path]);

        var run = Assert.IsType<RunTabViewModel>(shell.ActiveTab);
        Assert.NotNull(run.Explorer);
        Assert.NotNull(run.Document);
        Assert.True(run.IsExplorerVisible);
        Assert.False(run.IsErrorVisible);
        Assert.False(run.IsLoadingVisible);
        Assert.Equal("baseline.json", run.Title);
        Assert.Equal(new TabViewModel[] { shell.Start, run, shell.Compare }, shell.Tabs);
        Assert.Single(shell.Start.RecentFiles);
        Assert.Equal("baseline.json", shell.Start.RecentFiles[0].FileName);
        Assert.Equal("1 files", shell.Start.RecentCountText);
        Assert.False(shell.Start.IsRecentEmpty);
        Assert.Contains(shell.Compare.Documents, d => ReferenceEquals(d, run.Document));
        Assert.True(File.Exists(PrefsPath));

        var again = await shell.OpenDocumentAsync(path, activate: false);
        Assert.Same(run, again);
        Assert.Single(shell.Tabs.OfType<RunTabViewModel>());
        Assert.Single(shell.Start.RecentFiles);
    }

    [Fact]
    public async Task OpenDocument_InvalidJsonAndMissingFile_ShowErrorState()
    {
        Directory.CreateDirectory(_directory);
        var broken = Path.Combine(_directory, "broken.json");
        File.WriteAllText(broken, "{ not json");
        var missing = Path.Combine(_directory, "missing.json");
        var shell = CreateShell();

        var run = await shell.OpenDocumentAsync(broken, activate: true);

        Assert.NotNull(run);
        Assert.Same(run, shell.ActiveTab);
        Assert.True(run.IsErrorVisible);
        Assert.False(run.IsLoadingVisible);
        Assert.False(run.IsExplorerVisible);
        Assert.Contains("Cannot parse", run.ErrorMessage);
        Assert.Null(run.Document);

        var run2 = await shell.OpenDocumentAsync(missing, activate: true);
        Assert.NotNull(run2);
        Assert.True(run2.IsErrorVisible);
        Assert.Contains("file not found", run2.ErrorMessage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task RunExplorer_FiltersRollupsAndSelection()
    {
        var shell = CreateShell();
        var path = WriteOrders("run.json", 101400);
        await shell.OpenPathsAsync([path]);
        var run = Assert.IsType<RunTabViewModel>(shell.ActiveTab);
        var explorer = run.Explorer!;

        Assert.Equal(3, explorer.View.Spans.Count);
        Assert.Equal(["GET /orders", "db.query", "serialize.json"], explorer.RollupRows.Select(r => r.Name));
        Assert.Equal("3", explorer.SpanCountText);
        Assert.Equal("15.42 ms", explorer.TotalDurationText);
        Assert.Equal("3 distinct names · sorted by Duration", explorer.RollupMetaText);
        Assert.False(explorer.HasActiveFilters);

        explorer.Query = "db";
        Assert.Equal(["db.query"], explorer.View.Spans.Select(s => s.Name));
        Assert.Single(explorer.RollupRows);
        Assert.True(explorer.HasActiveFilters);
        Assert.Equal("1 filter", explorer.FilterInfoText);

        explorer.SelectSpanCommand.Execute(2L);
        Assert.Equal(2L, explorer.SelectedSpanId);
        Assert.True(explorer.HasSelectedSpan);
        Assert.False(explorer.HasNoSelectedSpan);
        Assert.Equal("db.query", explorer.InspectorSpanName);
        Assert.Equal("Npgsql · Client · ledger #2", explorer.InspectorSubtitle);
        Assert.Equal("#1 GET /orders", explorer.ParentLabel);
        Assert.True(explorer.HasParent);
        Assert.Equal("0", explorer.InspectorChildrenText);
        Assert.True(explorer.RollupRows[0].IsSelected);
        Assert.True(explorer.IsDurationMetric);

        explorer.ResetFiltersCommand.Execute(null);
        Assert.Equal(3, explorer.View.Spans.Count);
        Assert.False(explorer.HasActiveFilters);
        Assert.Equal(2L, explorer.SelectedSpanId);

        // Selecting a span the filter excludes clears the selection.
        explorer.Query = "orders";
        Assert.Null(explorer.SelectedSpanId);
        Assert.True(explorer.HasNoSelectedSpan);
    }

    [Fact]
    public async Task RunExplorer_SubtreeAndClearShortcuts()
    {
        var shell = CreateShell();
        await shell.OpenPathsAsync([WriteOrders("run.json", 101400)]);
        var explorer = ((RunTabViewModel)shell.ActiveTab).Explorer!;

        explorer.SelectSpanCommand.Execute(1L);
        explorer.ToggleSubtreeCommand.Execute(null);

        Assert.Equal(1L, explorer.SubtreeRootId);
        Assert.True(explorer.SubtreeActive);
        Assert.Equal("Clear subtree", explorer.SubtreeButtonText);
        Assert.Equal(3, explorer.View.Spans.Count);

        explorer.Query = "serialize";
        Assert.Single(explorer.View.Spans);

        explorer.HandleShortcut(ShortcutKind.Clear);
        Assert.Null(explorer.SubtreeRootId);
        Assert.Equal("serialize", explorer.Query);
        Assert.Single(explorer.View.Spans);

        explorer.HandleShortcut(ShortcutKind.Clear);
        Assert.Equal(string.Empty, explorer.Query);
        Assert.Equal(3, explorer.View.Spans.Count);
    }

    [Fact]
    public async Task RunExplorer_OpenOnlyRangeTimelineZoomAndCopy()
    {
        var trace = "00112233445566778899aabbccddeeff";
        var path = WriteSnapshot(
            "edge.json",
            Span(1, 0, "root", 0, 10000),
            // ReSharper disable RedundantArgumentDefaultValue
            new TestSnapshots.SpanSpec(2, 1, "open.span", "Bus", "Producer", 5000, 0, 0, 0, 0),
            // ReSharper restore RedundantArgumentDefaultValue
            Span(3, 1, "traced.span", 2000, 1000, traceId: trace));
        var shell = CreateShell();
        await shell.OpenPathsAsync([path]);
        var explorer = ((RunTabViewModel)shell.ActiveTab).Explorer!;

        Assert.True(explorer.HasOpenSpans);
        Assert.Equal("1 open span (endTimestamp = 0)", explorer.OpenSpansText);

        explorer.IsolateOpenSpansCommand.Execute(null);
        Assert.True(explorer.OpenOnly);
        Assert.Equal(["open.span"], explorer.View.Spans.Select(s => s.Name));

        explorer.ResetFiltersCommand.Execute(null);
        Assert.False(explorer.OpenOnly);

        explorer.SelectSpanCommand.Execute(3L);
        Assert.True(explorer.HasTraceId);
        Assert.Equal($"traceId: {trace}", explorer.TraceIdLine);
        Assert.False(explorer.HasSpanId);
        Assert.Equal("spanId: —", explorer.SpanIdLine);
        Assert.Equal("durationTicks: 1,000", explorer.DurationTicksLine);

        explorer.CopySpanNameCommand.Execute(null);
        await WaitUntil(() => _clipboard.Text == "traced.span");
        Assert.Equal("traced.span", _clipboard.Text);

        explorer.CopyTraceIdCommand.Execute(null);
        await WaitUntil(() => _clipboard.Text == trace);
        Assert.Equal(trace, _clipboard.Text);

        explorer.Range = new TimeRange(TimeSpan.Zero, TimeSpan.FromMilliseconds(2));
        Assert.True(explorer.HasWindow);
        Assert.StartsWith("Window:", explorer.WindowText, StringComparison.Ordinal);
        explorer.ClearWindowCommand.Execute(null);
        Assert.False(explorer.HasWindow);

        explorer.ZoomIn();
        Assert.True(explorer.Viewport.Window < explorer.Viewport.Total);
        explorer.ZoomOut();
        explorer.ZoomAt(2, 0.5);
        Assert.True(explorer.Viewport.Window < explorer.Viewport.Total);
        explorer.PanByFraction(0.2);
        explorer.Fit();
        Assert.Equal(explorer.Viewport.Total, explorer.Viewport.Window);
    }

    [Fact]
    public async Task Settings_UpdatePersistsAndFormatsAllTabs()
    {
        var shell = CreateShell();
        await shell.OpenPathsAsync([WriteOrders("run.json", 101400)]);
        var explorer = ((RunTabViewModel)shell.ActiveTab).Explorer!;
        var settingsChanged = 0;
        shell.SettingsChanged += (_, _) => settingsChanged++;

        shell.ShowSettings();
        var settings = Assert.IsType<SettingsViewModel>(shell.ActiveTab);
        Assert.Equal(0, settings.ThemeIndex);
        Assert.Equal(0, settings.DensityIndex);
        Assert.Equal(0, settings.BytesIndex);
        Assert.Equal(0, settings.DurationIndex);
        Assert.Equal(1, settings.HistoryIndex);
        Assert.True(settings.CanClearHistory);

        settings.ThemeIndex = 2;
        settings.DensityIndex = 1;
        settings.BytesIndex = 1;
        settings.DurationIndex = 1;
        settings.HistoryIndex = 2;

        Assert.Equal(5, settingsChanged);
        Assert.Equal(ThemePreference.Dark, _theme.Applied);
        Assert.Equal(ThemePreference.Dark, shell.Settings.Theme);
        Assert.Equal(RowDensity.Comfortable, shell.Settings.Density);
        Assert.Equal(ByteUnits.Iec, shell.Settings.Bytes);
        Assert.Equal(DurationFormat.AlwaysMilliseconds, shell.Settings.Duration);
        Assert.Equal(50, shell.Settings.MaxRecentFiles);

        var loaded = new ViewerPreferencesStore(PrefsPath).Load();
        Assert.Equal(ThemePreference.Dark, loaded.Settings.Theme);
        Assert.Equal(50, loaded.Settings.MaxRecentFiles);

        Assert.All(explorer.RollupRows, r => Assert.Equal(32, r.RowHeight));
        Assert.Equal("334.0 KiB", explorer.AllocatedText);

        settings.ThemeIndex = -1;
        Assert.Equal(5, settingsChanged);
    }

    [Fact]
    public async Task Compare_RecomputesSortsSelectsSwapsAndJumps()
    {
        var shell = CreateShell();
        var baselinePath = WriteOrders("baseline.json", 101400);
        var currentPath = WriteOrders("regressed.json", 150000, dbAllocated: 3000);

        await shell.OpenPathsAsync([baselinePath, currentPath]);

        var compare = shell.Compare;
        Assert.Same(compare, shell.ActiveTab);
        Assert.NotNull(compare.Baseline);
        Assert.NotNull(compare.Current);
        await compare.PendingRecompute;

        Assert.True(compare.IsTableVisible);
        Assert.False(compare.IsEmptySlotsVisible);
        Assert.False(compare.IsMessageVisible);
        Assert.Equal(2, shell.Tabs.OfType<RunTabViewModel>().Count());
        Assert.Equal(3, compare.RowItems.Count);

        var first = compare.RowItems[0];
        Assert.Equal("GET /orders > db.query", first.Identity);
        Assert.Same(first, compare.SelectedRow);
        Assert.True(first.IsSelected);
        Assert.Equal(DiffRowStatus.Matched, first.Status);
        Assert.False(first.HasBadge);
        Assert.Equal(DeltaDirection.Regression, first.DurationDirection);
        Assert.Equal(DeltaDirection.Regression, first.AllocatedDirection);
        Assert.Equal(DeltaDirection.Neutral, first.CountDirection);
        Assert.True(compare.HasSelectedRow);
        Assert.False(compare.HasNoSelectedRow);
        Assert.Equal("GET /orders > db.query", compare.InspectorIdentity);
        Assert.Equal("Matched by NamePath across both snapshots", compare.InspectorSubtitle);
        Assert.Equal(DeltaDirection.Regression, compare.InspectorBadgeKind);
        Assert.Contains("duration", compare.BadgeText);
        Assert.Equal(DeltaDirection.Regression, compare.DurationMetric.Direction);
        Assert.Equal("+4.86 ms ↑", compare.DurationMetric.DeltaText);
        Assert.Equal(DeltaDirection.Neutral, compare.CountMetric.Direction);
        Assert.Equal(DeltaDirection.Regression, compare.AllocatedMetric.Direction);

        // Sort toggles direction on the active column.
        compare.SortCommand.Execute(DiffSortColumn.Identity);
        Assert.Equal(DiffSortColumn.Identity, compare.SortColumn);
        Assert.False(compare.SortDescending);
        Assert.StartsWith("Identity (NamePath) ↑", compare.IdentityHeaderText, StringComparison.Ordinal);
        Assert.True(compare.IsIdentitySortActive);
        Assert.False(compare.IsDurationSortActive);

        compare.SortCommand.Execute(DiffSortColumn.Identity);
        Assert.True(compare.SortDescending);
        Assert.StartsWith("Identity (NamePath) ↓", compare.IdentityHeaderText, StringComparison.Ordinal);

        compare.SortCommand.Execute(DiffSortColumn.DurationDelta);
        Assert.True(compare.SortDescending);
        Assert.True(compare.IsDurationSortActive);

        // Keyboard navigation clamps at the ends.
        var moved = 0;
        compare.SelectionMoved += () => moved++;
        compare.HandleShortcut(ShortcutKind.SelectNext);
        Assert.Equal(1, moved);
        Assert.Equal(compare.RowItems[1].Identity, compare.SelectedRow?.Identity);
        compare.HandleShortcut(ShortcutKind.SelectNext);
        compare.HandleShortcut(ShortcutKind.SelectNext);
        Assert.Equal(compare.RowItems[^1].Identity, compare.SelectedRow?.Identity);
        compare.HandleShortcut(ShortcutKind.SelectPrevious);
        Assert.Equal(compare.RowItems[^2].Identity, compare.SelectedRow?.Identity);
        Assert.True(compare.HandleShortcut(ShortcutKind.ToggleInspector));
        Assert.False(compare.InspectorVisible);

        // Selecting the regressed row then swapping flips the inspector direction.
        var dbRow = compare.RowItems.Single(r => r.Identity == "GET /orders > db.query");
        dbRow.SelectCommand.Execute(null);
        Assert.Same(dbRow, compare.SelectedRow);
        Assert.True(dbRow.IsSelected);
        Assert.Equal(DeltaDirection.Regression, compare.InspectorBadgeKind);

        compare.SwapCommand.Execute(null);
        await compare.PendingRecompute;
        Assert.Same(compare.Documents[1], compare.Baseline);
        Assert.Same(compare.Documents[0], compare.Current);
        Assert.Equal(1, compare.BaselineIndex);
        Assert.Equal(0, compare.CurrentIndex);
        var improved = compare.RowItems.Single(r => r.Identity == "GET /orders > db.query");
        Assert.Equal(DeltaDirection.Improvement, improved.DurationDirection);
        improved.SelectCommand.Execute(null);
        Assert.Equal(DeltaDirection.Improvement, compare.InspectorBadgeKind);

        // Settings changes rebuild formatted row text and inspector metrics.
        shell.UpdateSettings(shell.Settings with { Duration = DurationFormat.AlwaysMilliseconds, Bytes = ByteUnits.Iec });
        Assert.Equal(DeltaDirection.Improvement, compare.DurationMetric.Direction);
        Assert.Contains("ms", compare.DurationMetric.DeltaText);

        // Identity change resets sorting and recomputes.
        compare.IdentityIndex = 2; // Source
        Assert.Equal("Source", compare.Identity.Label);
        Assert.StartsWith("Example: Web > Npgsql", compare.ExampleText, StringComparison.Ordinal);
        Assert.Equal(DiffSortColumn.DurationDelta, compare.SortColumn);
        Assert.True(compare.SortDescending);
        await compare.PendingRecompute;
        Assert.NotEmpty(compare.RowItems);

        // Filtering an explorer jumps to the right run tab with the derived query.
        compare.FilterBaselineCommand.Execute(null);
        Assert.Equal(TabKind.Run, shell.ActiveTab.Kind);
        var run = Assert.IsType<RunTabViewModel>(shell.ActiveTab);
        Assert.NotNull(run.Explorer);
        Assert.Equal("Web", run.Explorer.Query);
        Assert.NotEmpty(run.Explorer.View.Spans);
        Assert.True(run.Explorer.HasActiveFilters);

        // Closing run tabs keeps compare slots in the picker list.
        foreach (var tab in shell.Tabs.OfType<RunTabViewModel>().ToArray())
        {
            shell.CloseTab(tab);
        }

        Assert.Empty(shell.Tabs.OfType<RunTabViewModel>());
        Assert.Contains(compare.Baseline, compare.Documents);
        Assert.Contains(compare.Current, compare.Documents);
    }

    [Fact]
    public async Task Compare_ChooseSlotsAndPickersUsePickerService()
    {
        var shell = CreateShell();
        var baselinePath = WriteOrders("baseline.json", 101400);
        var currentPath = WriteOrders("regressed.json", 150000);

        _picker.NextFile = baselinePath;
        await shell.ChooseCompareSlotAsync(baselineSlot: true);
        Assert.NotNull(shell.Compare.Baseline);
        Assert.Null(shell.Compare.Current);
        Assert.Same(shell.Compare, shell.ActiveTab);
        Assert.True(shell.Compare.IsEmptySlotsVisible);
        Assert.Equal(0, shell.Compare.BaselineIndex);
        Assert.Equal(-1, shell.Compare.CurrentIndex);

        _picker.NextFile = currentPath;
        await shell.ChooseCompareSlotAsync(baselineSlot: false);
        await shell.Compare.PendingRecompute;
        Assert.NotNull(shell.Compare.Current);
        Assert.False(shell.Compare.IsEmptySlotsVisible);
        Assert.True(shell.Compare.IsTableVisible);
        Assert.Equal(2, shell.Compare.Documents.Count);

        shell.Compare.BaselineIndex = 0;
        shell.Compare.CurrentIndex = 1;
        await shell.Compare.PendingRecompute;
        Assert.Same(shell.Compare.Documents[0], shell.Compare.Baseline);
        Assert.Same(shell.Compare.Documents[1], shell.Compare.Current);

        // A transient -1 from the picker control does not clear a chosen slot.
        shell.Compare.BaselineIndex = -1;
        Assert.NotNull(shell.Compare.Baseline);
        Assert.Equal(0, shell.Compare.BaselineIndex);
    }

    [Fact]
    public async Task Compare_WithDocumentAndRecentForCompareSetSlots()
    {
        var shell = CreateShell();
        var firstPath = WriteOrders("first.json", 101400);
        var secondPath = WriteOrders("second.json", 150000);
        var first = await shell.OpenDocumentAsync(firstPath, activate: true);
        var second = await shell.OpenDocumentAsync(secondPath, activate: true);

        shell.CompareWithDocument(first!.Document!);
        Assert.Same(shell.Compare, shell.ActiveTab);
        Assert.Same(first.Document, shell.Compare.Baseline);
        Assert.Null(shell.Compare.Current);
        await shell.Compare.PendingRecompute;

        await shell.OpenRecentForCompareAsync(secondPath);
        Assert.Same(first.Document, shell.Compare.Baseline);
        Assert.Same(second!.Document, shell.Compare.Current);
        await shell.Compare.PendingRecompute;
        Assert.Equal(3, shell.Compare.RowItems.Count);

        // Comparing with the current document swaps it into the baseline and keeps the old baseline as current.
        shell.CompareWithDocument(second.Document!);
        Assert.Same(second.Document, shell.Compare.Baseline);
        Assert.Same(first.Document, shell.Compare.Current);
        await shell.Compare.PendingRecompute;
        Assert.False(shell.Compare.IsEmptySlotsVisible);
        Assert.True(shell.Compare.IsTableVisible);
        Assert.Equal(DeltaDirection.Improvement, shell.Compare.RowItems.Single(r => r.Identity == "GET /orders > db.query").DurationDirection);
    }

    [Fact]
    public async Task RecentFiles_RemoveConfirmClearAndMissingState()
    {
        var shell = CreateShell();
        var first = WriteOrders("first.json", 101400);
        var second = WriteOrders("second.json", 150000);
        await shell.OpenPathsAsync([first]);
        await shell.OpenPathsAsync([second]);
        Assert.Equal(2, shell.Start.RecentFiles.Count);
        Assert.Equal("second.json", shell.Start.RecentFiles[0].FileName);
        Assert.False(shell.Start.RecentFiles[0].IsMissing);
        Assert.True(shell.Start.RecentFiles[0].IsPresent);
        Assert.Equal("first.json", shell.Start.RecentFiles[1].FileName);

        shell.RemoveRecent(first);
        Assert.Single(shell.Start.RecentFiles);
        Assert.Single(new ViewerPreferencesStore(PrefsPath).Load().RecentFiles);

        shell.ShowSettings();
        var settings = Assert.IsType<SettingsViewModel>(shell.ActiveTab);
        shell.BeginClearHistory();
        Assert.True(shell.ConfirmingClearHistory);
        Assert.True(shell.Start.ConfirmingClearHistory);
        Assert.False(shell.Start.ShowClearLink);
        Assert.True(settings.ConfirmingClearHistory);
        shell.CancelClearHistory();
        Assert.False(shell.ConfirmingClearHistory);
        Assert.False(settings.ConfirmingClearHistory);
        Assert.Single(shell.Start.RecentFiles);

        shell.ClearRecentFiles();
        Assert.Empty(shell.Start.RecentFiles);
        Assert.True(shell.Start.IsRecentEmpty);
        Assert.Empty(new ViewerPreferencesStore(PrefsPath).Load().RecentFiles);
        Assert.False(settings.CanClearHistory);

        var missingPath = Path.Combine(_directory, "gone.json");
        var prefs = new ViewerPreferences();
        prefs.RecordRecent(new RecentFile(missingPath, 5, 1234, DateTimeOffset.Now));
        new ViewerPreferencesStore(PrefsPath).Save(prefs);
        var reloaded = CreateShell();
        var item = Assert.Single(reloaded.Start.RecentFiles);
        Assert.True(item.IsMissing);
        Assert.False(item.IsPresent);
        Assert.Equal("File not found on disk", item.Subtitle);
        Assert.Equal("—", item.SpansText);
        Assert.Equal("—", item.DurationText);
    }

    [Fact]
    public async Task Shortcuts_DispatchPerActiveTabAndCycleTabs()
    {
        var shell = CreateShell();
        await shell.OpenPathsAsync([WriteOrders("run.json", 101400)]);
        var run = Assert.IsType<RunTabViewModel>(shell.ActiveTab);
        var explorer = run.Explorer!;

        var focused = 0;
        explorer.FocusSearchRequested += () => focused++;

        Assert.True(shell.HandleShortcut(ShortcutKind.FocusSearch));
        Assert.Equal(1, focused);
        Assert.True(explorer.InspectorVisible);
        shell.HandleShortcut(ShortcutKind.ToggleInspector);
        Assert.False(explorer.InspectorVisible);
        shell.HandleShortcut(ShortcutKind.ZoomIn);
        Assert.True(explorer.Viewport.Window < explorer.Viewport.Total);
        shell.HandleShortcut(ShortcutKind.Fit);
        Assert.Equal(explorer.Viewport.Total, explorer.Viewport.Window);

        shell.ShowCompare();
        Assert.False(shell.HandleShortcut(ShortcutKind.FocusSearch));
        Assert.True(shell.Compare.InspectorVisible);
        Assert.True(shell.HandleShortcut(ShortcutKind.ToggleInspector));
        Assert.False(shell.Compare.InspectorVisible);

        shell.CycleTab(1);
        Assert.Same(shell.Start, shell.ActiveTab);
        shell.CycleTab(-1);
        Assert.Same(shell.Compare, shell.ActiveTab);
        shell.ActivateTabIndex(1);
        Assert.Same(run, shell.ActiveTab);
        shell.ActivateTabIndex(99);
        Assert.Same(run, shell.ActiveTab);

        shell.CloseTab(run);
        Assert.DoesNotContain(run, shell.Tabs);
        Assert.Same(shell.Compare, shell.ActiveTab);
        shell.CloseTab(shell.Compare);
        Assert.Contains(shell.Compare, shell.Tabs);
    }

    private static async Task WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++)
        {
            await Task.Delay(10);
        }
    }

    private sealed class FakePicker : ISnapshotPicker
    {
        public string? NextFile { get; set; }

        public IReadOnlyList<string> NextFiles { get; set; } = [];

        public Task<string?> PickOneAsync() => Task.FromResult(NextFile);

        public Task<IReadOnlyList<string>> PickMultipleAsync() => Task.FromResult(NextFiles);
    }

    private sealed class FakeTheme : IThemeService
    {
        public ThemePreference? Applied { get; private set; }

        public void Apply(ThemePreference preference) => Applied = preference;
    }

    private sealed class FakeClipboard : IClipboardService
    {
        public string? Text { get; private set; }

        public Task SetTextAsync(string text)
        {
            Text = text;
            return Task.CompletedTask;
        }
    }
}
