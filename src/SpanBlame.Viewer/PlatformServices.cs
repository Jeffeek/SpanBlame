using Avalonia.Controls;
using Avalonia.Input.Platform;
using SpanBlame.Viewer.ViewModels;

namespace SpanBlame.Viewer;

/// <summary>Avalonia implementations of the view-model platform services.</summary>
internal sealed class AvaloniaPlatformServices : ISnapshotPicker, IClipboardService
{
    public TopLevel? TopLevel { get; set; }

    public Task<string?> PickOneAsync() => FilePickers.PickOneAsync(TopLevel);

    public Task<IReadOnlyList<string>> PickMultipleAsync() => FilePickers.PickMultipleAsync(TopLevel);

    public async Task SetTextAsync(string text)
    {
        var clipboard = TopLevel?.Clipboard;
        if (clipboard is not null)
        {
            await clipboard.SetTextAsync(text);
        }
    }
}
