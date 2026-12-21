using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Primitives;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Run Explorer tab view: loading, error, or the bound Run Explorer view model.</summary>
public sealed class RunTabView : UserControl
{
    public RunTabView()
    {
        var p = Palette.Current;
        var root = new Grid { Background = Ui.Brush(p.Surface) };
        root.Children.Add(BuildLoading(p).WithBinding(Visual.IsVisibleProperty, nameof(RunTabViewModel.IsLoadingVisible)));
        root.Children.Add(BuildError(p).WithBinding(Visual.IsVisibleProperty, nameof(RunTabViewModel.IsErrorVisible)));
        var explorerHost = new ContentControl();
        explorerHost
            .WithBinding(ContentControl.ContentProperty, nameof(RunTabViewModel.Explorer))
            .WithBinding(Visual.IsVisibleProperty, nameof(RunTabViewModel.IsExplorerVisible));
        root.Children.Add(explorerHost);
        Content = root;
    }

    private static Grid BuildLoading(Palette p)
    {
        var stack = new StackPanel
        {
            Spacing = 12,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        stack.Children.Add(Ui.BoundLabel(nameof(RunTabViewModel.LoadingText), Type.BodySm, p.OnSurface));
        stack.Children.Add(new ProgressBar
        {
            IsIndeterminate = true,
            Width = 140,
            Height = 4,
            Foreground = Ui.Brush(p.Primary),
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        var cancel = Ui.SecondaryButton("Cancel", p).WithBinding(Button.CommandProperty, nameof(RunTabViewModel.CancelLoadCommand));
        cancel.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(cancel);
        var grid = new Grid { Background = Ui.Brush(p.Surface) };
        grid.Children.Add(stack);
        return grid;
    }

    private static Grid BuildError(Palette p)
    {
        var stack = new StackPanel { Spacing = 16, Margin = new Thickness(24) };
        var bannerGrid = new Grid
        {
            ColumnDefinitions = Ui.Columns(Metrics.Auto, Metrics.Star, Metrics.Auto),
            ColumnSpacing = 8,
        };
        bannerGrid.Put(Ui.Icon(Icons.Error, 18, p.Error), 0, 0);
        bannerGrid.Put(Ui.BoundLabel(nameof(RunTabViewModel.ErrorMessage), Type.BodySm, p.OnErrorContainer, wrap: true), 1, 0);
        TextBlock? openAnother = null;
        openAnother = Ui.Link(
            "Open another",
            () =>
            {
                if (openAnother?.DataContext is RunTabViewModel vm)
                {
                    vm.OpenAnotherCommand.Execute(null);
                }
            },
            p.OnErrorContainer,
            Type.LabelSm,
            underline: true);
        openAnother.HorizontalAlignment = HorizontalAlignment.Right;
        bannerGrid.Put(openAnother, 2, 0);
        stack.Children.Add(Ui.Box(bannerGrid, p.ErrorContainer, p.Error, 0, new Thickness(12, 8)));
        stack.Children.Add(Ui.SecondaryButton("Close tab", p).WithBinding(Button.CommandProperty, nameof(RunTabViewModel.CloseCommand)));
        var grid = new Grid { Background = Ui.Brush(p.Surface) };
        grid.Children.Add(stack);
        return grid;
    }
}
