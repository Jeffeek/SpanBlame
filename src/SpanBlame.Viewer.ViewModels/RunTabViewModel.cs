using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.ViewModels;

/// <summary>One Run Explorer document tab: loading, error, and loaded-explorer states.</summary>
public sealed partial class RunTabViewModel : TabViewModel, IShortcutTarget, IDisposable
{
    private readonly ViewerShellViewModel _shell;
    private CancellationTokenSource? _cts = new();
    private bool _cancelled;

    public RunTabViewModel(ViewerShellViewModel shell, string path)
        : base(TabKind.Run, System.IO.Path.GetFileName(path), TabIcon.None, closeable: true)
    {
        _shell = shell;
        Path = path;
        try
        {
            FileSizeBytes = new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    public string Path { get; }

    public string FileName => Title;

    public long FileSizeBytes { get; }

    public RunDocument? Document { get; private set; }

    public bool IsCancelled => _cancelled;

    public string LoadingText
    {
        get
        {
            var size = FileSizeBytes > 0 ? $" ({ValueFormatter.FormatFileSize(FileSizeBytes)})" : string.Empty;
            return $"Reading {Title}{size}…";
        }
    }

    public bool IsLoadingVisible => Loading && ErrorMessage is null && Explorer is null;

    public bool IsErrorVisible => ErrorMessage is not null;

    public bool IsExplorerVisible => Explorer is not null;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoadingVisible))]
    private bool _loading = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsErrorVisible))]
    [NotifyPropertyChangedFor(nameof(IsLoadingVisible))]
    private string? _errorMessage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsExplorerVisible))]
    [NotifyPropertyChangedFor(nameof(IsLoadingVisible))]
    private RunExplorerViewModel? _explorer;

    internal CancellationToken LoadToken => _cts?.Token ?? new CancellationToken(canceled: true);

    public override void ApplySettings(ViewerSettings settings) => Explorer?.ApplySettings(settings);

    public bool HandleShortcut(ShortcutKind kind) => Explorer?.HandleShortcut(kind) ?? false;

    internal void SetError(string message)
    {
        Loading = false;
        ErrorMessage = message;
    }

    internal void SetDocument(RunDocument document, RunExplorerViewModel explorer)
    {
        Document = document;
        Loading = false;
        Explorer = explorer;
    }

    internal void Cancel()
    {
        _cancelled = true;
        _cts?.Cancel();
    }

    public void Dispose()
    {
        _cts?.Dispose();
        _cts = null;
    }

    [RelayCommand]
    private void CancelLoad()
    {
        Cancel();
        _shell.CloseTab(this);
    }

    [RelayCommand]
    private void Close() => _shell.CloseTab(this);

    [RelayCommand]
    private Task OpenAnotherAsync() => _shell.OpenFileAsync();
}
