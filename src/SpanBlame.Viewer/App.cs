using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public sealed class App : Application, IThemeService
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        DataTemplates.Add(new FuncDataTemplate<StartViewModel>((_, _) => new StartView()));
        DataTemplates.Add(new FuncDataTemplate<RunTabViewModel>((_, _) => new RunTabView()));
        DataTemplates.Add(new FuncDataTemplate<RunExplorerViewModel>((_, _) => new RunExplorerView()));
        DataTemplates.Add(new FuncDataTemplate<CompareViewModel>((_, _) => new CompareView()));
        DataTemplates.Add(new FuncDataTemplate<SettingsViewModel>((_, _) => new SettingsView()));
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AvaloniaPlatformServices();
            var shell = new ViewerShellViewModel(new ViewerPreferencesStore(), services, this, services);
            desktop.MainWindow = new MainWindow(shell, services);
        }

        base.OnFrameworkInitializationCompleted();
    }

    public void Apply(ThemePreference preference)
    {
        RequestedThemeVariant = preference switch
        {
            ThemePreference.Light => ThemeVariant.Light,
            ThemePreference.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default,
        };
    }
}

internal sealed class MainWindow : Window
{
    private readonly MainPage _page;

    public MainWindow(ViewerShellViewModel shell, AvaloniaPlatformServices services)
    {
        Title = "SpanBlame.Viewer";
        Width = 1280;
        Height = 800;
        MinWidth = 1024;
        MinHeight = 700;
        services.TopLevel = this;
        _page = new MainPage(shell);
        Content = _page;
        AddHandler(KeyDownEvent, OnWindowKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    private void OnWindowKeyDown(object? sender, KeyEventArgs e) => _page.HandleKey(e);
}
