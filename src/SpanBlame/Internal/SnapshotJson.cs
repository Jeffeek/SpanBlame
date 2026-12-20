using System.Diagnostics;
using System.Text.Json.Serialization;

namespace SpanBlame.Internal;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SpanSnapshotDto))]
internal sealed partial class SnapshotJsonContext : JsonSerializerContext;

internal sealed class SpanSnapshotDto
{
    public int Version { get; set; }

    public long StopwatchFrequency { get; set; }

    public List<SpanRecordDto>? Spans { get; set; }
}

internal sealed class SpanRecordDto
{
    public long Id { get; set; }

    public long ParentId { get; set; }

    public string? Name { get; set; }

    public string? Source { get; set; }

    [JsonConverter(typeof(JsonStringEnumConverter<ActivityKind>))]
    public ActivityKind Kind { get; set; }

    public string? TraceId { get; set; }

    public string? SpanId { get; set; }

    public long StartTimestamp { get; set; }

    public long EndTimestamp { get; set; }

    public long DurationTicks { get; set; }

    public long AllocatedBytes { get; set; }

    public long CpuTimeTicks { get; set; }
}
