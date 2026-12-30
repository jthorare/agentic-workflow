namespace Aw.Sindri.Infrastructure.Workshop.Proxy;

internal sealed record TrafficSample(
    string Method,
    string Path,
    int Status,
    long DurationMs,
    string? Traceparent,
    DateTimeOffset TimestampUtc,
    bool Uncovered);
