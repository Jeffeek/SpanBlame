using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

public sealed class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var state = new ViewerState();
            state.LoadPreferences();
            ApplyThemePreference(state.Preferences.Settings.Theme);
            desktop.MainWindow = new MainWindow(state);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public static void ApplyThemePreference(ThemePreference preference)
    {
        if (Current is null)
        {
            return;
        }

        Current.RequestedThemeVariant = preference switch
        {
            ThemePreference.Light => ThemeVariant.Light,
            ThemePreference.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}

public sealed class MainWindow : Window
{
    private readonly MainPage _page;

    public MainWindow(ViewerState state)
    {
        Title = "SpanBlame.Viewer";
        Width = 1280;
        Height = 800;
        MinWidth = 1024;
        MinHeight = 700;
        _page = new MainPage(state);
        Content = _page;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e) => _page.HandleKey(e);
}
