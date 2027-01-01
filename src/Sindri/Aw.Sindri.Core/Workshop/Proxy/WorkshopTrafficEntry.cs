namespace Aw.Sindri.Core.Workshop.Proxy;

/// <summary>One scrubbed request observed by the workshop reverse-proxy front door.</summary>
/// <param name="Id">Monotonic 1-based entry sequence number.</param>
/// <param name="Method">HTTP method.</param>
/// <param name="Path">Scrubbed request path and query.</param>
/// <param name="Status">HTTP response status code.</param>
/// <param name="DurationMs">Elapsed forwarding duration in milliseconds.</param>
/// <param name="Traceparent">W3C traceparent header propagated for the request, scrubbed.</param>
/// <param name="TimestampUtc">UTC timestamp when the request completed.</param>
/// <param name="Uncovered">True when the request was not covered by the front door.</param>
public sealed record WorkshopTrafficEntry(
    long Id,
    string Method,
    string Path,
    int Status,
    long DurationMs,
    string? Traceparent,
    DateTimeOffset TimestampUtc,
    bool Uncovered);
