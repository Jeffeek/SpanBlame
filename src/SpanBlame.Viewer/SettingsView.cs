using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Settings: appearance, number formatting, and recent-file history.</summary>
public sealed class SettingsView : UserControl
{
    public SettingsView()
    {
        Content = Build(Palette.Current);
    }

    private static ScrollViewer Build(Palette p)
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
        header.Children.Add(Ui.BoundLabel(nameof(SettingsViewModel.PreferencesPathText), Type.BodySm, p.OnSurfaceVariant, wrap: true));
        column.Children.Add(Ui.WithBottomHairline(header, p.OutlineVariant));

        var appearance = Section(p, "Appearance");
        appearance.Children.Add(SettingRow(p, "Theme", PickerFor(
            nameof(SettingsViewModel.ThemeOptions),
            nameof(SettingsViewModel.ThemeIndex),
            p)));
        appearance.Children.Add(SettingRow(p, "Table row height", PickerFor(
            nameof(SettingsViewModel.DensityOptions),
            nameof(SettingsViewModel.DensityIndex),
            p)));
        column.Children.Add(appearance);

        var formatting = Section(p, "Number formatting");
        formatting.Children.Add(SettingRow(p, "Allocated bytes unit", PickerFor(
            nameof(SettingsViewModel.ByteUnitOptions),
            nameof(SettingsViewModel.BytesIndex),
            p)));
        formatting.Children.Add(SettingRow(p, "Duration unit", PickerFor(
            nameof(SettingsViewModel.DurationOptions),
            nameof(SettingsViewModel.DurationIndex),
            p)));
        column.Children.Add(formatting);

        var recent = Section(p, "Recent files");
        recent.Children.Add(SettingRow(p, "Max history", PickerFor(
            nameof(SettingsViewModel.HistoryOptions),
            nameof(SettingsViewModel.HistoryIndex),
            p)));

        var clear = Ui.SecondaryButton("Clear history", p)
            .WithBinding(Button.CommandProperty, nameof(SettingsViewModel.BeginClearHistoryCommand))
            .WithBinding(InputElement.IsEnabledProperty, nameof(SettingsViewModel.CanClearHistory));
        recent.Children.Add(clear);

        var confirmButtons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
        };
        confirmButtons.Children.Add(Ui.SecondaryButton("Cancel", p).WithBinding(Button.CommandProperty, nameof(SettingsViewModel.CancelClearHistoryCommand)));
        confirmButtons.Children.Add(Ui.DangerButton("Clear history", p).WithBinding(Button.CommandProperty, nameof(SettingsViewModel.ClearHistoryCommand)));
        var confirmStack = new StackPanel { Spacing = 8 };
        confirmStack.Children.Add(Ui.BoundLabel(nameof(SettingsViewModel.ConfirmMessage), Type.BodySm, p.OnErrorContainer, wrap: true));
        confirmStack.Children.Add(confirmButtons);
        recent.Children.Add(Ui.Box(confirmStack, p.ErrorContainer, p.Error, 0, new Thickness(12, 12))
            .WithBinding(Visual.IsVisibleProperty, nameof(SettingsViewModel.ConfirmingClearHistory)));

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

    private static Border PickerFor(string itemsPath, string selectedPath, Palette p)
    {
        var picker = Ui.Picker(p, 220)
            .WithBinding(ItemsControl.ItemsSourceProperty, itemsPath)
            .WithBinding(SelectingItemsControl.SelectedIndexProperty, selectedPath, BindingMode.TwoWay);
        return Ui.PickerBox(picker, p.SurfaceContainerLowest, p.OutlineVariant);
    }
}
