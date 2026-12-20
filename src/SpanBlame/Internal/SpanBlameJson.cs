using System.Diagnostics;
using System.Text.Json.Serialization;

namespace SpanBlame.Internal;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SpanSnapshotDto))]
[JsonSerializable(typeof(SpanDiffDto))]
internal sealed partial class SpanBlameJsonContext : JsonSerializerContext;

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

internal sealed class SpanDiffDto
{
    public int Version { get; set; }

    public List<SpanDiffEntryDto>? Entries { get; set; }
}

internal sealed class SpanDiffEntryDto
{
    public string? Identity { get; set; }

    public SpanCostDto? Baseline { get; set; }

    public SpanCostDto? Current { get; set; }
}

internal sealed class SpanCostDto
{
    public int Count { get; set; }

    public long DurationTicks { get; set; }

    public long CpuTimeTicks { get; set; }

    public long AllocatedBytes { get; set; }
}
