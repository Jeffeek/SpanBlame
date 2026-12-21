using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace SpanBlame.Viewer;

/// <summary>Factory helpers that keep the design system's spacing, typography, and colors consistent.</summary>
public static class Ui
{
    private static readonly Cursor _handCursor = new(StandardCursorType.Hand);

    public static ControlTheme ButtonTheme { get; } = CreateButtonTheme();

    public static ControlTheme RowItemTheme { get; } = CreateRowItemTheme();

    public static SolidColorBrush Brush(Color color) => new(color);

    public static T WithBinding<T>(
        this T control,
        AvaloniaProperty property,
        string path,
        BindingMode mode = BindingMode.OneWay,
        IValueConverter? converter = null)
        where T : AvaloniaObject
    {
        control.Bind(property, new Binding(path) { Mode = mode, Converter = converter });
        return control;
    }

    public static TextBlock Label(string text, TextStyle style, Color color, bool wrap = false)
    {
        return new TextBlock
        {
            Text = text,
            FontFamily = style.Family,
            FontSize = style.Size,
            FontWeight = style.Weight,
            Foreground = Brush(color),
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            TextTrimming = wrap ? TextTrimming.None : TextTrimming.CharacterEllipsis,
        };
    }

    public static TextBlock BoundLabel(string path, TextStyle style, Color color, bool wrap = false)
        => Label(string.Empty, style, color, wrap).WithBinding(TextBlock.TextProperty, path);

    public static TextBlock Icon(string glyph, double size, Color color)
    {
        return new TextBlock
        {
            Text = glyph,
            FontFamily = Fonts.Icons,
            FontSize = size,
            Foreground = Brush(color),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
    }

    public static TextBlock Link(string text, Action onClick, Color color, TextStyle? style = null, bool underline = false)
    {
        var label = Label(text, style ?? Type.LabelMd, color);
        if (underline)
        {
            label.TextDecorations = TextDecorations.Underline;
        }

        label.Background = Brushes.Transparent;
        label.Cursor = _handCursor;
        label.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(label).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                onClick();
            }
        };
        return label;
    }

    public static T Clickable<T>(T control, Action onClick, bool handCursor = true)
        where T : Control
    {
        if (handCursor)
        {
            control.Cursor = _handCursor;
        }

        control.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(control).Properties.IsLeftButtonPressed)
            {
                e.Handled = true;
                onClick();
            }
        };
        return control;
    }

    public static Border Hairline(Color color)
        => new() { Height = 1, Background = Brush(color), HorizontalAlignment = HorizontalAlignment.Stretch };

    public static Border VHairline(Color color)
        => new() { Width = 1, Background = Brush(color), VerticalAlignment = VerticalAlignment.Stretch };

    public static Grid WithBottomHairline(Control content, Color color)
    {
        var grid = new Grid { RowDefinitions = Rows(Metrics.Auto, Metrics.Px(1)) };
        grid.Put(content, 0, 0);
        grid.Put(Hairline(color), 0, 1);
        return grid;
    }

    public static Border Box(Control content, Color background, Color? stroke = null, double radius = 0, Thickness? padding = null)
    {
        return new Border
        {
            Child = content,
            Background = Brush(background),
            BorderBrush = stroke is null ? null : Brush(stroke.Value),
            BorderThickness = stroke is null ? new Thickness(0) : new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Padding = padding ?? new Thickness(0),
        };
    }

    public static Grid DashedBox(Control content, Color background, Color stroke, Thickness padding)
    {
        var grid = new Grid();
        grid.Children.Add(new Border { Child = content, Background = Brush(background), Padding = padding });
        grid.Children.Add(new DashedOutline(stroke));
        return grid;
    }

    public static Button PrimaryButton(string text, Action onClick, Palette p, string? glyph = null)
        => BuildButton(text, onClick, p.Primary, p.OnPrimary, null, glyph);

    public static Button PrimaryButton(string text, Palette p, string? glyph = null)
        => BuildButton(text, null, p.Primary, p.OnPrimary, null, glyph);

    public static Button SecondaryButton(string text, Action onClick, Palette p, string? glyph = null)
        => BuildButton(text, onClick, p.SurfaceContainerLowest, p.OnSurface, p.OutlineVariant, glyph);

    public static Button SecondaryButton(string text, Palette p, string? glyph = null)
        => BuildButton(text, null, p.SurfaceContainerLowest, p.OnSurface, p.OutlineVariant, glyph);

    public static Button BoundSecondaryButton(string textPath, Palette p, string? glyph = null)
    {
        var button = SecondaryButton(string.Empty, p, glyph);
        var content = (StackPanel)button.Content!;
        var text = (TextBlock)content.Children[^1];
        text.WithBinding(TextBlock.TextProperty, textPath);
        return button;
    }

    public static Button DangerButton(string text, Action onClick, Palette p)
        => BuildButton(text, onClick, p.Error, p.OnError, null, null);

    public static Button DangerButton(string text, Palette p)
        => BuildButton(text, null, p.Error, p.OnError, null, null);

    public static Button IconButton(string glyph, string tooltip, Action onClick, Color foreground, Color background)
    {
        var button = IconButton(glyph, tooltip, foreground, background);
        button.Click += (_, _) => onClick();
        return button;
    }

    public static Button IconButton(string glyph, string tooltip, Color foreground, Color background)
    {
        var button = new Button
        {
            Content = Icon(glyph, 18, foreground),
            Background = Brush(background),
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(Metrics.RadiusSm),
            Padding = new Thickness(0),
            Width = 32,
            Height = 32,
            MinWidth = 0,
            MinHeight = 0,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Theme = ButtonTheme,
        };
        ToolTip.SetTip(button, tooltip);
        AttachHover(button);
        return button;
    }

    public static Border Badge(string text, Color background, Color foreground)
        => Box(Label(text, Type.LabelSm, foreground), background, null, Metrics.RadiusXs, new Thickness(6, 2));

    public static Control BoundStatCell(string label, string valuePath, Palette p, bool secondary = false)
    {
        var stack = new StackPanel { Spacing = 0 };
        stack.Children.Add(Label(label, Type.LabelSm, p.OnSurfaceVariant));
        stack.Children.Add(BoundLabel(valuePath, secondary ? Type.MonoMd : Type.MonoLg, secondary ? p.OnSurfaceVariant : p.OnSurface));
        return stack;
    }

    public static Border PickerBox(Control content, Color background, Color stroke)
    {
        return new Border
        {
            Child = content,
            Background = Brush(background),
            BorderBrush = Brush(stroke),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(Metrics.RadiusSm),
            Padding = new Thickness(8, 0),
            Height = Metrics.ButtonHeight,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    public static ComboBox Picker(Palette p, double width)
    {
        return new ComboBox
        {
            Width = width,
            Height = 28,
            MinWidth = 0,
            MinHeight = 0,
            Padding = new Thickness(0),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            FontFamily = Fonts.Sans,
            FontSize = 12,
            Foreground = Brush(p.OnSurface),
            VerticalAlignment = VerticalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
    }

    public static Border SearchBox(TextBox entry, Palette p)
    {
        entry.Foreground = Brush(p.OnSurface);
        entry.PlaceholderForeground = Brush(p.OnSurfaceVariant);
        entry.Background = Brushes.Transparent;
        entry.BorderThickness = new Thickness(0);
        entry.CaretBrush = Brush(p.OnSurface);
        entry.FontFamily = Fonts.Sans;
        entry.FontSize = 12;
        entry.Height = 28;
        entry.MinHeight = 0;
        entry.MinWidth = 0;
        entry.Padding = new Thickness(0);
        entry.VerticalAlignment = VerticalAlignment.Center;
        entry.VerticalContentAlignment = VerticalAlignment.Center;
        var grid = new Grid
        {
            ColumnDefinitions = Columns(Metrics.Auto, Metrics.Star),
            ColumnSpacing = 8,
        };
        grid.Put(Icon(Icons.Search, 16, p.OnSurfaceVariant), 0, 0);
        grid.Put(entry, 1, 0);
        var box = Box(grid, p.SurfaceContainerLowest, p.OutlineVariant, Metrics.RadiusSm, new Thickness(8, 0));
        box.Height = Metrics.ButtonHeight;
        return box;
    }

    public static ColumnDefinitions Columns(params GridLength[] widths)
    {
        var definitions = new ColumnDefinitions();
        foreach (var width in widths)
        {
            definitions.Add(new ColumnDefinition(width));
        }

        return definitions;
    }

    public static RowDefinitions Rows(params GridLength[] heights)
    {
        var definitions = new RowDefinitions();
        foreach (var height in heights)
        {
            definitions.Add(new RowDefinition(height));
        }

        return definitions;
    }

    public static T Put<T>(this Grid grid, T view, int column, int row, int columnSpan = 1, int rowSpan = 1)
        where T : Control
    {
        Grid.SetColumn(view, column);
        Grid.SetRow(view, row);
        if (columnSpan != 1)
        {
            Grid.SetColumnSpan(view, columnSpan);
        }

        if (rowSpan != 1)
        {
            Grid.SetRowSpan(view, rowSpan);
        }

        grid.Children.Add(view);
        return view;
    }

    private static Button BuildButton(string text, Action? onClick, Color background, Color foreground, Color? stroke, string? glyph)
    {
        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (glyph is not null)
        {
            content.Children.Add(Icon(glyph, 16, foreground));
        }

        content.Children.Add(new TextBlock
        {
            Text = text,
            Foreground = Brush(foreground),
            FontFamily = Fonts.Sans,
            FontWeight = FontWeight.Medium,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var button = new Button
        {
            Content = content,
            Background = Brush(background),
            Foreground = Brush(foreground),
            BorderBrush = stroke is null ? null : Brush(stroke.Value),
            BorderThickness = stroke is null ? new Thickness(0) : new Thickness(1),
            CornerRadius = new CornerRadius(Metrics.RadiusSm),
            Padding = new Thickness(12, 0),
            Height = Metrics.ButtonHeight,
            MinHeight = 0,
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Theme = ButtonTheme,
        };
        AttachHover(button);
        if (onClick is not null)
        {
            button.Click += (_, _) => onClick();
        }

        return button;
    }

    private static void AttachHover(Button button)
    {
        button.PointerEntered += (_, _) => button.Opacity = 0.88;
        button.PointerExited += (_, _) => button.Opacity = 1;
        button.PointerPressed += (_, _) => button.Opacity = 0.72;
        button.PointerReleased += (_, _) => button.Opacity = button.IsPointerOver ? 0.88 : 1;
    }

    private static ControlTheme CreateButtonTheme()
    {
        var theme = new ControlTheme(typeof(Button));
        theme.Setters.Add(new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<Button>((button, _) =>
        {
            var presenter = new ContentPresenter { Name = "PART_ContentPresenter" };
            presenter.Bind(ContentPresenter.ContentProperty, button.GetObservable(ContentControl.ContentProperty));
            presenter.Bind(ContentPresenter.ContentTemplateProperty, button.GetObservable(ContentControl.ContentTemplateProperty));
            presenter.Bind(Layoutable.HorizontalAlignmentProperty, button.GetObservable(ContentControl.HorizontalContentAlignmentProperty));
            presenter.Bind(Layoutable.VerticalAlignmentProperty, button.GetObservable(ContentControl.VerticalContentAlignmentProperty));
            var border = new Border { Name = "PART_Border", Child = presenter };
            border.Bind(Border.BackgroundProperty, button.GetObservable(TemplatedControl.BackgroundProperty));
            border.Bind(Border.BorderBrushProperty, button.GetObservable(TemplatedControl.BorderBrushProperty));
            border.Bind(Border.BorderThicknessProperty, button.GetObservable(TemplatedControl.BorderThicknessProperty));
            border.Bind(Border.CornerRadiusProperty, button.GetObservable(TemplatedControl.CornerRadiusProperty));
            border.Bind(Border.PaddingProperty, button.GetObservable(TemplatedControl.PaddingProperty));
            return border;
        })));
        return theme;
    }

    private static ControlTheme CreateRowItemTheme()
    {
        var theme = new ControlTheme(typeof(ListBoxItem));
        theme.Setters.Add(new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        theme.Setters.Add(new Setter(Layoutable.HorizontalAlignmentProperty, HorizontalAlignment.Stretch));
        theme.Setters.Add(new Setter(TemplatedControl.PaddingProperty, new Thickness(0)));
        theme.Setters.Add(new Setter(Layoutable.MinHeightProperty, 0.0));
        theme.Setters.Add(new Setter(TemplatedControl.BackgroundProperty, Brushes.Transparent));
        theme.Setters.Add(new Setter(TemplatedControl.TemplateProperty, new FuncControlTemplate<ListBoxItem>((item, _) =>
        {
            var presenter = new ContentPresenter();
            presenter.Bind(ContentPresenter.ContentProperty, item.GetObservable(ContentControl.ContentProperty));
            presenter.Bind(ContentPresenter.ContentTemplateProperty, item.GetObservable(ContentControl.ContentTemplateProperty));
            presenter.Bind(Layoutable.HorizontalAlignmentProperty, item.GetObservable(ContentControl.HorizontalContentAlignmentProperty));
            return presenter;
        })));
        return theme;
    }

    private sealed class DashedOutline : Control
    {
        private readonly IBrush _brush;

        public DashedOutline(Color color)
        {
            _brush = Brush(color);
            IsHitTestVisible = false;
        }

        public override void Render(DrawingContext context)
        {
            var pen = new Pen(_brush, 1, new DashStyle(new double[] { 4, 4 }, 0));
            context.DrawRectangle(pen, new Rect(Bounds.Size), 0);
        }
    }
}
