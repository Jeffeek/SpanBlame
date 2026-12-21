using Avalonia.Controls;
using Avalonia.Input;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public partial class RunExplorerView : UserControl
{
    private RunExplorerViewModel? _vm;

    public RunExplorerView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null)
            {
                _vm.FocusSearchRequested -= OnFocusSearch;
            }

            _vm = DataContext as RunExplorerViewModel;
            if (_vm is not null)
            {
                _vm.FocusSearchRequested += OnFocusSearch;
            }
        };
    }

    private void OnFocusSearch() => SearchBox.Focus();

    private void OnClearWindow(object? sender, PointerPressedEventArgs e)
    {
        if (_vm is not null)
        {
            _vm.ClearWindowCommand.Execute(null);
        }
    }

    private void OnRollupsTab(object? sender, PointerPressedEventArgs e) => SelectTab(0);

    private void OnTopTab(object? sender, PointerPressedEventArgs e) => SelectTab(1);

    private void SelectTab(int index)
    {
        if (_vm is not null)
        {
            _vm.SelectBottomTabCommand.Execute(index);
        }
    }

    private void OnRowClick(object? sender, PointerPressedEventArgs e)
    {
        switch (sender)
        {
            case Control { DataContext: RollupRowViewModel rollup }:
                rollup.SelectCommand.Execute(null);
                break;
            case Control { DataContext: TopConsumerRowViewModel top }:
                top.SelectCommand.Execute(null);
                break;
        }
    }
}
