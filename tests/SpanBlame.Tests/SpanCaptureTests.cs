using System.Diagnostics;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class SpanCaptureTests
{
    [Fact]
    public void StartStop_RecordsSpanWithLatency()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Capture.Basic");

        // ReSharper disable once ExplicitCallerInfoArgument
        var activity = source.StartActivity("work");
        Assert.NotNull(activity);
        SpinWait.SpinUntil(() => false, 5);
        activity.Dispose();

        var span = Assert.Single(session.GetSpans());
        Assert.Equal("work", span.Name);
        Assert.Equal("SpanBlame.Tests.Capture.Basic", span.Source);
        Assert.Equal(0, span.ParentId);
        Assert.True(span.Duration > TimeSpan.Zero);
        Assert.True(span.EndTimestamp >= span.StartTimestamp);
    }

    [Fact]
    public void Nested_RecordsParentChild()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Capture.Nested");

        // ReSharper disable once ExplicitCallerInfoArgument
        var root = source.StartActivity("root");
        Assert.NotNull(root);
        // ReSharper disable once ExplicitCallerInfoArgument
        var child = source.StartActivity("child");
        Assert.NotNull(child);
        child.Dispose();
        root.Dispose();

        var spans = session.GetSpans();
        Assert.Equal(2, spans.Count);
        var rootRecord = Assert.Single(spans, s => s.Name == "root");
        var childRecord = Assert.Single(spans, s => s.Name == "child");
        Assert.Equal(rootRecord.Id, childRecord.ParentId);
        Assert.Equal(0, rootRecord.ParentId);
        Assert.True(childRecord.StartTimestamp >= rootRecord.StartTimestamp);
    }

    [Fact]
    public async Task ConcurrentSpans_HaveUniqueIdsAndResolvedParents()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Capture.Concurrent");
        var ct = TestContext.Current.CancellationToken;

        var tasks = Enumerable.Range(0, 16).Select(i => Task.Run(() =>
        {
            // ReSharper disable once AccessToDisposedClosure
            using (source.StartActivity($"parent-{i}"))
            {
                // ReSharper disable once AccessToDisposedClosure
                using (source.StartActivity($"child-{i}"))
                {
                }
            }
        }, ct));
        await Task.WhenAll(tasks);

        var spans = session.GetSpans();
        Assert.Equal(32, spans.Count);
        Assert.Equal(spans.Count, spans.Select(s => s.Id).Distinct().Count());
        var ids = spans.Select(s => s.Id).ToHashSet();
        Assert.All(spans, s => Assert.True(s.ParentId == 0 || ids.Contains(s.ParentId)));
        Assert.Equal(spans.Select(s => s.Id), spans.Select(s => s.Id).Order());
    }

    [Fact]
    public void SpanFromUnrelatedSource_StillCaptured()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Capture.Other");

        // ReSharper disable once ExplicitCallerInfoArgument
        using (source.StartActivity("other"))
        {
            Assert.Single(session.GetSpans());
        }
    }
}
