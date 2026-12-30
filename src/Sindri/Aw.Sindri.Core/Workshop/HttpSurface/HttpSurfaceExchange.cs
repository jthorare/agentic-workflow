namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>One recorded HTTP exchange with extracted JSON-path fields for X-Ray inspection and capsule verification.</summary>
/// <param name="Sequence">Monotonic sequence number within the runner.</param>
/// <param name="Method">HTTP method sent.</param>
/// <param name="Path">Request path sent.</param>
/// <param name="RequestBody">Request payload sent.</param>
/// <param name="StatusCode">HTTP status code received.</param>
/// <param name="DurationMs">Elapsed duration in milliseconds.</param>
/// <param name="ResponseBody">Response body received.</param>
/// <param name="TraceParent">Optional W3C traceparent header.</param>
/// <param name="IsDuplicateCopy">True when this exchange was a replayed duplicate webhook copy.</param>
/// <param name="Paths">Bounded JSON-path fields extracted from the response body.</param>
public sealed record HttpSurfaceExchange(
    long Sequence,
    string Method,
    string Path,
    string RequestBody,
    int StatusCode,
    double DurationMs,
    string ResponseBody,
    string? TraceParent,
    bool IsDuplicateCopy,
    IReadOnlyList<JsonPathEntry> Paths);
