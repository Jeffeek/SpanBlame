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

        var activity = source.StartActivity("work");
        Assert.NotNull(activity);
        SpinWait.SpinUntil(() => false, 5);
        activity!.Dispose();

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

        var root = source.StartActivity("root");
        Assert.NotNull(root);
        var child = source.StartActivity("child");
        Assert.NotNull(child);
        child!.Dispose();
        root!.Dispose();

        var spans = session.GetSpans();
        Assert.Equal(2, spans.Count);
        var rootRecord = Assert.Single(spans, s => s.Name == "root");
        var childRecord = Assert.Single(spans, s => s.Name == "child");
        Assert.Equal(rootRecord.Id, childRecord.ParentId);
        Assert.Equal(0, rootRecord.ParentId);
        Assert.True(childRecord.StartTimestamp >= rootRecord.StartTimestamp);
    }

    [Fact]
    public void SpanFromUnrelatedSource_StillCaptured()
    {
        using var session = SpanBlameSession.Start(TestSession.SpansOnly);
        using var source = new ActivitySource("SpanBlame.Tests.Capture.Other");

        using (source.StartActivity("other"))
        {
            Assert.Single(session.GetSpans());
        }
    }
}
