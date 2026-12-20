namespace SpanBlame;

/// <summary>
/// Options for <see cref="SpanBlameSession.Start(SpanBlameOptions)"/>.
/// </summary>
public sealed class SpanBlameOptions
{
    /// <summary>Default options: allocations and CPU samples are captured through EventPipe.</summary>
    public static SpanBlameOptions Default { get; } = new();

    /// <summary>
    /// Capture allocation ticks through an in-process EventPipe session and attribute them to spans.
    /// </summary>
    public bool CaptureAllocations { get; init; } = true;

    /// <summary>
    /// Capture CPU samples through an in-process EventPipe session and attribute them to spans.
    /// </summary>
    public bool CaptureCpuSamples { get; init; } = true;

    /// <summary>Size of the EventPipe circular buffer in megabytes.</summary>
    public int EventPipeBufferMB { get; init; } = 64;
}
