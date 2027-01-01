namespace Aw.Sindri.Core.Workshop.HttpSurface;

/// <summary>Raw transport reply from one HTTP surface request.</summary>
/// <param name="StatusCode">HTTP status code returned by the server.</param>
/// <param name="DurationMs">Elapsed round-trip time in milliseconds.</param>
/// <param name="Body">Response payload text.</param>
/// <param name="TraceParent">Optional W3C traceparent header value returned or propagated.</param>
/// <param name="Failure">Optional transport-level error detail.</param>
public sealed record HttpSurfaceReply(
    int StatusCode,
    double DurationMs,
    string Body,
    string? TraceParent = null,
    string? Failure = null);
