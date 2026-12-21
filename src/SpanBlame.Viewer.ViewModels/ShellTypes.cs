using CommunityToolkit.Mvvm.ComponentModel;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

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

/// <summary>A view model that handles view-level shortcuts forwarded by the shell.</summary>
public interface IShortcutTarget
{
    bool HandleShortcut(ShortcutKind kind);
}

public enum TabKind
{
    Start,
    Run,
    Compare,
    Settings,
}

public enum TabIcon
{
    None,
    Home,
    Compare,
    Settings,
}

/// <summary>One document tab in the shell. The matching view is resolved from the view model type.</summary>
public abstract class TabViewModel : ObservableObject
{
    protected TabViewModel(TabKind kind, string title, TabIcon icon, bool closeable)
    {
        Kind = kind;
        Title = title;
        Icon = icon;
        Closeable = closeable;
    }

    public TabKind Kind { get; }

    public string Title { get; }

    public TabIcon Icon { get; }

    public bool Closeable { get; }

    public virtual void ApplySettings(ViewerSettings settings)
    {
    }
}
