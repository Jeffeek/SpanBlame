using Avalonia.Controls;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

public partial class StartView : UserControl
{
    public StartView()
    {
        InitializeComponent();
        DropTarget.Attach(Dropzone, paths =>
        {
            if (DataContext is StartViewModel vm)
            {
                _ = vm.OpenPathsAsync(paths);
            }
        });
    }
}
