using Avalonia.Controls;
using Avalonia.Input;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public partial class CompareView : UserControl
{
    private CompareViewModel? _vm;

    public CompareView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_vm is not null)
            {
                _vm.SelectionMoved -= OnSelectionMoved;
            }

            _vm = DataContext as CompareViewModel;
            if (_vm is not null)
            {
                _vm.SelectionMoved += OnSelectionMoved;
            }
        };
    }

    private void OnSelectionMoved()
    {
        if (_vm?.SelectedRow is { } row)
        {
            DiffTable.ScrollIntoView(row);
        }
    }

    // ReSharper disable once UnusedMember.Local
    // ReSharper disable once UnusedParameter.Local
    private void OnRowClick(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: DiffRowViewModel row })
        {
            row.SelectCommand.Execute(null);
        }
    }
}
