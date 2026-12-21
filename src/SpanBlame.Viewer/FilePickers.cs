using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace SpanBlame.Viewer;

internal static class FilePickers
{
    private static readonly FilePickerFileType _jsonFiles = new("SpanBlame snapshot")
    {
        Patterns = new[] { "*.json" },
        MimeTypes = new[] { "application/json" },
    };

    public static async Task<string?> PickOneAsync(TopLevel? topLevel)
    {
        if (topLevel?.StorageProvider is not { } storage)
        {
            return null;
        }

        try
        {
            var results = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open snapshot",
                AllowMultiple = false,
                FileTypeFilter = new[] { _jsonFiles },
            });
            return results.Count > 0 ? results[0].TryGetLocalPath() : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    public static async Task<IReadOnlyList<string>> PickMultipleAsync(TopLevel? topLevel)
    {
        if (topLevel?.StorageProvider is not { } storage)
        {
            return [];
        }

        try
        {
            var results = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open two snapshots to compare",
                AllowMultiple = true,
                FileTypeFilter = new[] { _jsonFiles },
            });
            return [.. results.Select(r => r.TryGetLocalPath()).Where(p => p is not null).Select(p => p!).Take(2)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return [];
        }
    }
}
