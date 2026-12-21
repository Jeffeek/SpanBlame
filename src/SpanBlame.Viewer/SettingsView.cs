using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer;

/// <summary>Settings: appearance, number formatting, and recent-file history.</summary>
public sealed class SettingsView : UserControl
{
    public SettingsView(MainPage host, Palette palette, ViewerSettings settings)
    {
        Content = Build(host, palette, settings);
    }

    private static ScrollViewer Build(MainPage host, Palette p, ViewerSettings settings)
    {
        var column = new StackPanel
        {
            Spacing = 24,
            Margin = new Thickness(24),
            MaxWidth = 560,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var header = new StackPanel { Spacing = 4 };
        header.Children.Add(Ui.Label("Settings", Type.HeadlineLg, p.OnSurface));
        header.Children.Add(Ui.Label($"Stored locally in {host.PreferencesPath}.", Type.BodySm, p.OnSurfaceVariant, wrap: true));
        column.Children.Add(Ui.WithBottomHairline(header, p.OutlineVariant));

        var appearance = Section(p, "Appearance");
        appearance.Children.Add(SettingRow(p, "Theme", PickerFor(
            ["System", "Light", "Dark"],
            (int)settings.Theme,
            index => host.UpdateSettings(settings with { Theme = (ThemePreference)index }),
            p)));
        appearance.Children.Add(SettingRow(p, "Table row height", PickerFor(
            ["Compact (26 px)", "Comfortable (32 px)"],
            (int)settings.Density,
            index => host.UpdateSettings(settings with { Density = (RowDensity)index }),
            p)));
        column.Children.Add(appearance);

        var formatting = Section(p, "Number formatting");
        formatting.Children.Add(SettingRow(p, "Allocated bytes unit", PickerFor(
            ["Decimal (KB / MB)", "Binary (KiB / MiB)"],
            (int)settings.Bytes,
            index => host.UpdateSettings(settings with { Bytes = (ByteUnits)index }),
            p)));
        formatting.Children.Add(SettingRow(p, "Duration unit", PickerFor(
            ["Auto (ms / s)", "Always milliseconds (ms)"],
            (int)settings.Duration,
            index => host.UpdateSettings(settings with { Duration = (DurationFormat)index }),
            p)));
        column.Children.Add(formatting);

        var recent = Section(p, "Recent files");
        var options = ViewerSettings.RecentHistoryOptions;
        recent.Children.Add(SettingRow(p, "Max history", PickerFor(
            [.. options.Select(static o => o.ToString(CultureInfo.InvariantCulture))],
            Math.Max(0, options.ToList().IndexOf(settings.MaxRecentFiles)),
            index => host.UpdateSettings(settings with { MaxRecentFiles = options[Math.Clamp(index, 0, options.Count - 1)] }),
            p)));

        var count = host.RecentFiles.Count;
        if (host.ConfirmingClearHistory)
        {
            recent.Children.Add(Ui.ConfirmPanel(
                $"Remove all {count} entries from recent snapshots? Files on disk will not be deleted.",
                "Clear history",
                host.ClearRecentFiles,
                host.CancelClearHistory,
                p));
        }
        else
        {
            var clear = Ui.SecondaryButton("Clear history", host.BeginClearHistory, p);
            clear.IsEnabled = count > 0;
            recent.Children.Add(clear);
        }

        column.Children.Add(recent);

        return new ScrollViewer { Content = column, Background = Ui.Brush(p.Surface) };
    }

    private static StackPanel Section(Palette p, string title)
    {
        var stack = new StackPanel { Spacing = 12 };
        stack.Children.Add(Ui.Hairline(p.OutlineVariant));
        stack.Children.Add(Ui.Label(title, Type.HeadlineSm, p.OnSurfaceVariant));
        return stack;
    }

    private static Grid SettingRow(Palette p, string label, Control control)
    {
        var grid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Star, Metrics.Auto),
            ColumnSpacing = 16,
        };
        grid.Put(Ui.Label(label, Type.BodyMd, p.OnSurface), 0, 0);
        control.HorizontalAlignment = HorizontalAlignment.Right;
        grid.Put(control, 1, 0);
        return grid;
    }

    private static Border PickerFor(string[] items, int selectedIndex, Action<int> onSelected, Palette p)
    {
        var picker = Ui.Picker(items, selectedIndex, 220, p, onSelected);
        return Ui.PickerBox(picker, p.SurfaceContainerLowest, p.OutlineVariant);
    }
}
