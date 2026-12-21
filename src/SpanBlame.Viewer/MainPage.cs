using System.Collections.Specialized;
using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>
/// Application shell view: document tab strip and a content host whose view is resolved from the
/// active view model type. All behavior lives in <see cref="ViewerShellViewModel"/>.
/// </summary>
public sealed class MainPage : UserControl
{
    private readonly ViewerShellViewModel _vm;
    private Grid _headerHost = null!;
    private ContentControl _contentHost = null!;
    private bool _rebuildScheduled;

    public MainPage(ViewerShellViewModel vm)
    {
        _vm = vm;
        DataContext = vm;
        vm.PropertyChanged += OnVmPropertyChanged;
        vm.Tabs.CollectionChanged += OnTabsChanged;
        vm.SettingsChanged += (_, _) => RequestRebuild();
        if (Application.Current is { } app)
        {
            app.ActualThemeVariantChanged += (_, _) => RequestRebuild();
        }

        BuildShell();
    }

    public void HandleKey(KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (mods.HasFlag(KeyModifiers.Control))
        {
            if (e.Key == Key.O)
            {
                e.Handled = true;
                _ = mods.HasFlag(KeyModifiers.Shift) ? _vm.OpenCompareAsync() : _vm.OpenFileAsync();
                return;
            }

            if (e.Key == Key.F)
            {
                e.Handled = true;
                _vm.HandleShortcut(ShortcutKind.FocusSearch);
                return;
            }

            if (e.Key == Key.I)
            {
                e.Handled = true;
                _vm.HandleShortcut(ShortcutKind.ToggleInspector);
                return;
            }

            if (e.Key == Key.W)
            {
                e.Handled = true;
                _vm.CloseTab(_vm.ActiveTab);
                return;
            }

            if (e.Key == Key.Tab)
            {
                e.Handled = true;
                _vm.CycleTab(mods.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                return;
            }

            if (e.Key == Key.OemComma)
            {
                e.Handled = true;
                _vm.ShowSettings();
                return;
            }

            var keyCode = (int)e.Key;
            if (keyCode >= (int)Key.D1 && keyCode <= (int)Key.D9)
            {
                e.Handled = true;
                _vm.ActivateTabIndex(keyCode - (int)Key.D1);
                return;
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_vm.ConfirmingClearHistory)
            {
                _vm.CancelClearHistory();
            }
            else
            {
                _vm.HandleShortcut(ShortcutKind.Clear);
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
                _vm.HandleShortcut(ShortcutKind.ZoomIn);
                break;
            case Key.Subtract:
            case Key.OemMinus:
                e.Handled = true;
                _vm.HandleShortcut(ShortcutKind.ZoomOut);
                break;
            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                _vm.HandleShortcut(ShortcutKind.Fit);
                break;
            case Key.Up:
                if (_vm.ActiveTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _vm.HandleShortcut(ShortcutKind.SelectPrevious);
                }

                break;
            case Key.Down:
                if (_vm.ActiveTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _vm.HandleShortcut(ShortcutKind.SelectNext);
                }

                break;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ViewerShellViewModel.ActiveTab))
        {
            RebuildHeader();
        }
    }

    private void OnTabsChanged(object? sender, NotifyCollectionChangedEventArgs e) => RebuildHeader();

    private void RequestRebuild()
    {
        if (_rebuildScheduled)
        {
            return;
        }

        _rebuildScheduled = true;
        Dispatcher.UIThread.Post(() =>
        {
            _rebuildScheduled = false;
            BuildShell();
        });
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
        _contentHost.WithBinding(ContentControl.ContentProperty, nameof(ViewerShellViewModel.ActiveTab));
        root.Put(_headerHost, 0, 0);
        root.Put(Ui.Hairline(p.OutlineVariant), 0, 1);
        root.Put(_contentHost, 0, 2);
        Content = root;
        RebuildHeader();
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
        foreach (var tab in _vm.Tabs)
        {
            tabStrip.Children.Add(BuildTabView(tab, p));
        }

        var tabsScroll = new ScrollViewer
        {
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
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
        right.Children.Add(Ui.IconButton(Icons.Settings, "Settings (Ctrl+,)", _vm.ShowSettings, p.OnSurfaceVariant, Colors.Transparent));
        _headerHost.Put(right, 2, 0);
    }

    private Grid BuildTabView(TabViewModel tab, Palette p)
    {
        var active = ReferenceEquals(tab, _vm.ActiveTab);
        var inner = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Auto, Metrics.Auto),
            ColumnSpacing = 8,
        };
        var column = 0;
        if (GlyphFor(tab.Icon) is { } glyph)
        {
            inner.Put(Ui.Icon(glyph, 15, active ? p.Primary : p.OnSurfaceVariant), column++, 0);
        }

        var titleStyle = tab.Kind == TabKind.Run ? Type.MonoSm : Type.LabelMd;
        inner.Put(Ui.Label(tab.Title, titleStyle, active ? p.OnSurface : p.OnSurfaceVariant), column++, 0);

        if (tab.Closeable)
        {
            var close = Ui.Icon(Icons.Close, 13, p.OnSurfaceVariant);
            close.Margin = new Thickness(2, 0, 0, 0);
            Ui.Clickable(close, () => _vm.CloseTab(tab));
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
        Ui.Clickable(tabBody, () => _vm.ShowTab(tab));
        return container;
    }

    private static string? GlyphFor(TabIcon icon) => icon switch
    {
        TabIcon.Home => Icons.Home,
        TabIcon.Compare => Icons.CompareArrows,
        TabIcon.Settings => Icons.Settings,
        _ => null,
    };
}
