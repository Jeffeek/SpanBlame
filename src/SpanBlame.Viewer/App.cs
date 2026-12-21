using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using SpanBlame.Viewer.Core;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public sealed partial class App : Application, IThemeService
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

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
