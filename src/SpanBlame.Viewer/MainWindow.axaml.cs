using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

internal sealed partial class MainWindow : Window
{
    private readonly ViewerShellViewModel _shell;

    public MainWindow(ViewerShellViewModel shell, AvaloniaPlatformServices services)
    {
        InitializeComponent();
        _shell = shell;
        services.TopLevel = this;
        DataContext = shell;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void OnCloseTabClick(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: TabViewModel tab })
        {
            _shell.CloseTab(tab);
        }
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e)
    {
        var mods = e.KeyModifiers;
        if (mods.HasFlag(KeyModifiers.Control))
        {
            switch (e.Key)
            {
                case Key.O:
                    e.Handled = true;
                    _ = mods.HasFlag(KeyModifiers.Shift) ? _shell.OpenCompareAsync() : _shell.OpenFileAsync();
                    return;
                case Key.F:
                    e.Handled = true;
                    _shell.HandleShortcut(ShortcutKind.FocusSearch);
                    return;
                case Key.I:
                    e.Handled = true;
                    _shell.HandleShortcut(ShortcutKind.ToggleInspector);
                    return;
                case Key.W:
                    e.Handled = true;
                    _shell.CloseTab(_shell.ActiveTab);
                    return;
                case Key.Tab:
                    e.Handled = true;
                    _shell.CycleTab(mods.HasFlag(KeyModifiers.Shift) ? -1 : 1);
                    return;
                case Key.OemComma:
                    e.Handled = true;
                    _shell.ShowSettings();
                    return;
            }

            var keyCode = (int)e.Key;
            if (keyCode >= (int)Key.D1 && keyCode <= (int)Key.D9)
            {
                e.Handled = true;
                _shell.ActivateTabIndex(keyCode - (int)Key.D1);
            }

            return;
        }

        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_shell.ConfirmingClearHistory)
            {
                _shell.CancelClearHistory();
            }
            else
            {
                _shell.HandleShortcut(ShortcutKind.Clear);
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
                _shell.HandleShortcut(ShortcutKind.ZoomIn);
                break;
            case Key.Subtract:
            case Key.OemMinus:
                e.Handled = true;
                _shell.HandleShortcut(ShortcutKind.ZoomOut);
                break;
            case Key.D0:
            case Key.NumPad0:
                e.Handled = true;
                _shell.HandleShortcut(ShortcutKind.Fit);
                break;
            case Key.Up:
                if (_shell.ActiveTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _shell.HandleShortcut(ShortcutKind.SelectPrevious);
                }

                break;
            case Key.Down:
                if (_shell.ActiveTab.Kind == TabKind.Compare)
                {
                    e.Handled = true;
                    _shell.HandleShortcut(ShortcutKind.SelectNext);
                }

                break;
        }
    }
}
