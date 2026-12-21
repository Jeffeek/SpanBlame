using Avalonia.Controls;
using Avalonia.Input;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public partial class RunTabView : UserControl
{
    public RunTabView() => InitializeComponent();

    private void OnOpenAnother(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { DataContext: RunTabViewModel vm })
        {
            vm.OpenAnotherCommand.Execute(null);
        }
    }
}
