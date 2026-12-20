namespace SpanBlame;

/// <summary>Fields that make up a span identity key for <see cref="SpanBlameDiff.Compare"/>.</summary>
[Flags]
public enum SpanIdentityParts
{
    /// <summary>Ancestry path of span names, for example <c>"GET /orders &gt; db.query"</c>.</summary>
    NamePath = 1,

    /// <summary>W3C trace id, placed before the path.</summary>
    TraceId = 2,

    /// <summary>Activity source name, qualified per path element as <c>"source:name"</c>.</summary>
    Source = 4,
}
