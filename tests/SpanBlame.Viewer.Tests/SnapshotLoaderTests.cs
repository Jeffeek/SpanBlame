using SpanBlame.Viewer.Core;

namespace SpanBlame.Viewer.Tests;

public sealed class SnapshotLoaderTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "SpanBlame.Viewer.Tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    private string Write(string name, string content)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, name);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void LoadFile_ValidSnapshot_Succeeds()
    {
        var snapshot = TestSnapshots.Create(new TestSnapshots.SpanSpec(1, 0, "GET /orders", Start: 0, End: 100, DurationTicks: 100));
        var path = Write("orders.json", snapshot.ToJson());

        var result = SnapshotLoader.LoadFile(path);

        Assert.True(result.IsSuccess);
        Assert.Equal(SnapshotLoadErrorKind.None, result.ErrorKind);
        Assert.Equal("orders.json", result.FileName);
        Assert.NotNull(result.Snapshot);
        Assert.Single(result.Snapshot!.Spans);
        Assert.True(result.FileSizeBytes > 0);
    }

    [Fact]
    public void LoadFile_MissingFile_ReportsFileNotFound()
    {
        var path = Path.Combine(_directory, "missing.json");
        var result = SnapshotLoader.LoadFile(path);

        Assert.False(result.IsSuccess);
        Assert.Equal(SnapshotLoadErrorKind.FileNotFound, result.ErrorKind);
        Assert.Equal("Cannot open missing.json: file not found.", result.ErrorMessage);
    }

    [Fact]
    public void LoadText_UnsupportedVersion_ReportsExpectedVersion()
    {
        const string json = """{"version":2,"stopwatchFrequency":10000000,"spans":[]}""";
        var result = SnapshotLoader.LoadText("orders-v2.json", json);

        Assert.False(result.IsSuccess);
        Assert.Equal(SnapshotLoadErrorKind.UnsupportedVersion, result.ErrorKind);
        Assert.Equal("Cannot open orders-v2.json: unsupported snapshot version 2 (expected version 1).", result.ErrorMessage);
    }

    [Fact]
    public void LoadText_InvalidJson_ReportsLineAndColumn()
    {
        const string json = "{\n  \"version\": 1,\n  \"spans\": [ {\"id\": } ]\n}";
        var result = SnapshotLoader.LoadText("broken.json", json);

        Assert.False(result.IsSuccess);
        Assert.Equal(SnapshotLoadErrorKind.InvalidJson, result.ErrorKind);
        Assert.StartsWith("Cannot parse broken.json: invalid JSON at line 3, column ", result.ErrorMessage);
        Assert.EndsWith(".", result.ErrorMessage);
    }

    [Fact]
    public void LoadText_EmptySpanList_IsValidEmptySnapshot()
    {
        var result = SnapshotLoader.LoadText("orders-empty.json", """{"version":1,"stopwatchFrequency":10000000,"spans":[]}""");

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Snapshot!.Spans);
        Assert.Equal(10_000_000, result.Snapshot.StopwatchFrequency);
    }

    [Fact]
    public async Task LoadFileAsync_ValidSnapshot_Succeeds()
    {
        var snapshot = TestSnapshots.Create(new TestSnapshots.SpanSpec(1, 0, "GET /orders", Start: 0, End: 100, DurationTicks: 100));
        var path = Write("orders.json", snapshot.ToJson());

        var result = await SnapshotLoader.LoadFileAsync(path, TestContext.Current.CancellationToken);

        Assert.True(result.IsSuccess);
        Assert.Single(result.Snapshot!.Spans);
    }

    [Fact]
    public async Task LoadFileAsync_MissingFile_ReportsFileNotFound()
    {
        var result = await SnapshotLoader.LoadFileAsync(Path.Combine(_directory, "missing.json"), TestContext.Current.CancellationToken);

        Assert.False(result.IsSuccess);
        Assert.Equal(SnapshotLoadErrorKind.FileNotFound, result.ErrorKind);
    }

    [Fact]
    public async Task LoadFileAsync_Cancelled_Throws()
    {
        var snapshot = TestSnapshots.Create(new TestSnapshots.SpanSpec(1, 0, "GET /orders", Start: 0, End: 100, DurationTicks: 100));
        var path = Write("orders.json", snapshot.ToJson());
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SnapshotLoader.LoadFileAsync(path, cts.Token));
    }
}
