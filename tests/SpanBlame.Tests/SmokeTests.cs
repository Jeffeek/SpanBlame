using System.Reflection;

namespace SpanBlame.Tests;

[Collection("Activity")]
public sealed class SmokeTests
{
    [Fact]
    public void LibraryAssembly_IsReferenced() => Assert.NotNull(Assembly.Load("SpanBlame"));
}

internal static class TestSession
{
    public static SpanBlameOptions SpansOnly { get; } = new() { CaptureAllocations = false, CaptureCpuSamples = false };
}
