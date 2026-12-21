namespace SpanBlame.Viewer.Core;

/// <summary>A loaded snapshot with its derived analysis.</summary>
public sealed class RunDocument
{
    public RunDocument(string path, SpanBlameSnapshot snapshot)
    {
        Path = System.IO.Path.GetFullPath(path);
        FileName = System.IO.Path.GetFileName(Path);
        Snapshot = snapshot;
        Analysis = RunAnalysis.Create(snapshot);
    }

    public string Path { get; }

    public string FileName { get; }

    public SpanBlameSnapshot Snapshot { get; }

    public RunAnalysis Analysis { get; }
}
