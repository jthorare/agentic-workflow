using Aw.Sindri.Core.Workshop.Otel;

namespace Aw.Sindri.Features.GetWorkshopXray;

/// <summary>
/// One correlated HTTP request and server-side OTLP trace entry for Workshop X-Ray.
/// Ported from Clawban, blood/workshop/xray.blood and blood/screens/workshop/screen.blood at 5abd7ff898fedcd195e856a6b92bd5ffcd26a1a0. See NOTICE.md.
/// </summary>
/// <param name="Method">HTTP method (for example 'GET').</param>
/// <param name="Path">Scrubbed request path and query.</param>
/// <param name="Status">HTTP response status code, or 0 when synthesized from OTLP spans without proxy traffic.</param>
/// <param name="DurationMs">Elapsed duration in milliseconds.</param>
/// <param name="TraceId">Correlated W3C trace identifier, or null when no spans matched.</param>
/// <param name="HandlerFile">Scrubbed server handler source file path, or null.</param>
/// <param name="HandlerLine">Server handler source line number, or null.</param>
/// <param name="HandlerFunction">Scrubbed server handler function name, or null.</param>
/// <param name="SqlQueries">Scrubbed normalized SQL queries executed during the request.</param>
internal sealed record WorkshopXrayEntry(
    string Method,
    string Path,
    int Status,
    long DurationMs,
    OtelTraceId? TraceId,
    string? HandlerFile,
    int? HandlerLine,
    string? HandlerFunction,
    IReadOnlyList<string> SqlQueries);
