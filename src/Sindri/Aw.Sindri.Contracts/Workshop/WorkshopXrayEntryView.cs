namespace Aw.Sindri.Contracts.Workshop;

/// <summary>One correlated HTTP request and server-side OTLP trace entry from GET /sindri/workshop/runs/{run}/xray.</summary>
/// <param name="Method">HTTP method.</param>
/// <param name="Path">Scrubbed request path and query.</param>
/// <param name="Status">HTTP status code, or 0 for OTLP-only traces.</param>
/// <param name="DurationMs">Elapsed duration in milliseconds.</param>
/// <param name="TraceId">W3C trace id, or null.</param>
/// <param name="HandlerFile">Scrubbed handler source file, or null.</param>
/// <param name="HandlerLine">Handler source line number, or null.</param>
/// <param name="HandlerFunction">Scrubbed handler function name, or null.</param>
/// <param name="SqlQueries">Scrubbed normalized SQL statements executed during the request.</param>
public sealed record WorkshopXrayEntryView(
    string Method,
    string Path,
    int Status,
    long DurationMs,
    string? TraceId,
    string? HandlerFile,
    int? HandlerLine,
    string? HandlerFunction,
    IReadOnlyList<string> SqlQueries);
