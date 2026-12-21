using System.Text.Json;
using System.Text.RegularExpressions;

namespace SpanBlame.Viewer.Core;

public enum SnapshotLoadErrorKind
{
    None,
    FileNotFound,
    InvalidJson,
    UnsupportedVersion,
    Io,
}

public sealed record SnapshotLoadResult(
    SpanBlameSnapshot? Snapshot,
    SnapshotLoadErrorKind ErrorKind,
    string? ErrorMessage,
    string FileName,
    long FileSizeBytes
)
{
    public bool IsSuccess => Snapshot is not null;

    public static SnapshotLoadResult Ok(SpanBlameSnapshot snapshot, string fileName, long fileSizeBytes)
        => new(snapshot, SnapshotLoadErrorKind.None, null, fileName, fileSizeBytes);

    public static SnapshotLoadResult Fail(SnapshotLoadErrorKind kind, string fileName, string message, long fileSizeBytes = 0)
        => new(null, kind, message, fileName, fileSizeBytes);
}

/// <summary>Reads span snapshot files and turns failures into user-facing messages.</summary>
public static partial class SnapshotLoader
{
    public const int SupportedVersion = 1;

    public static SnapshotLoadResult LoadFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var fileName = Path.GetFileName(path);
        if (!File.Exists(path))
        {
            return SnapshotLoadResult.Fail(
                SnapshotLoadErrorKind.FileNotFound,
                fileName,
                $"Cannot open {fileName}: file not found.");
        }

        long size;
        try
        {
            size = new FileInfo(path).Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            size = 0;
        }

        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SnapshotLoadResult.Fail(SnapshotLoadErrorKind.Io, fileName, $"Cannot open {fileName}: {ex.Message}", size);
        }

        return LoadText(fileName, json, size);
    }

    public static async Task<SnapshotLoadResult> LoadFileAsync(string path, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(path);
        var fileName = Path.GetFileName(path);
        long size = 0;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return SnapshotLoadResult.Fail(
                    SnapshotLoadErrorKind.FileNotFound,
                    fileName,
                    $"Cannot open {fileName}: file not found.");
            }

            size = info.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SnapshotLoadResult.Fail(SnapshotLoadErrorKind.Io, fileName, $"Cannot open {fileName}: {ex.Message}");
        }

        string json;
        try
        {
            json = await File.ReadAllTextAsync(path, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return SnapshotLoadResult.Fail(SnapshotLoadErrorKind.Io, fileName, $"Cannot open {fileName}: {ex.Message}", size);
        }

        cancellationToken.ThrowIfCancellationRequested();
        return await Task.Run(() => LoadText(fileName, json, size), cancellationToken).ConfigureAwait(false);
    }

    public static SnapshotLoadResult LoadText(string fileName, string json, long fileSizeBytes = 0)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            var snapshot = SpanBlameSnapshot.FromJson(json);
            return SnapshotLoadResult.Ok(snapshot, fileName, fileSizeBytes);
        }
        catch (NotSupportedException ex)
        {
            var match = VersionRegex().Match(ex.Message);
            var message = match.Success
                ? $"Cannot open {fileName}: unsupported snapshot version {match.Groups[1].Value} (expected version {SupportedVersion})."
                : $"Cannot open {fileName}: {ex.Message}";
            return SnapshotLoadResult.Fail(SnapshotLoadErrorKind.UnsupportedVersion, fileName, message, fileSizeBytes);
        }
        catch (JsonException ex)
        {
            var message = ex.LineNumber is { } line
                ? $"Cannot parse {fileName}: invalid JSON at line {line + 1}, column {(ex.BytePositionInLine ?? 0) + 1}."
                : $"Cannot parse {fileName}: invalid JSON.";
            return SnapshotLoadResult.Fail(SnapshotLoadErrorKind.InvalidJson, fileName, message, fileSizeBytes);
        }
    }

    [GeneratedRegex(@"Unsupported snapshot version (\d+)")]
    private static partial Regex VersionRegex();
}
