using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;

namespace SpanBlame.Viewer;

/// <summary>Lets the Start dropzone accept dropped .json files on every desktop platform.</summary>
internal static class DropTarget
{
    public static void Attach(Control control, Action<string[]> onFiles)
    {
        DragDrop.SetAllowDrop(control, true);
        DragDrop.AddDragOverHandler(control, (_, e) =>
        {
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
        });
        DragDrop.AddDropHandler(control, (_, e) =>
        {
            e.Handled = true;
            try
            {
                var files = e.DataTransfer.TryGetFiles();
                if (files is null)
                {
                    return;
                }

                var paths = files
                    .Select(f => f.TryGetLocalPath())
                    .Where(p => p is not null && p.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    .Take(2)
                    .Select(p => p!)
                    .ToArray();
                if (paths.Length > 0)
                {
                    onFiles(paths);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
            }
        });
    }
}
