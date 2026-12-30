using System.Globalization;

namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>A single normalized OpenTelemetry span captured by the local workshop OTLP receiver.</summary>
/// <param name="TraceId">The W3C 32-hex trace identifier.</param>
/// <param name="SpanId">The W3C 16-hex span identifier.</param>
/// <param name="ParentSpanId">The optional parent span identifier, or null for a root span.</param>
/// <param name="ServiceName">The emitting service name ('service.name').</param>
/// <param name="Name">The span name.</param>
/// <param name="StartUnixNano">Span start time in Unix nanoseconds.</param>
/// <param name="EndUnixNano">Span end time in Unix nanoseconds.</param>
/// <param name="CodeFilePath">Optional source file path from 'code.file.path' or 'code.filepath'.</param>
/// <param name="CodeLineNumber">Optional source line number from 'code.line.number' or 'code.lineno'.</param>
/// <param name="CodeFunctionName">Optional function name from 'code.function.name' or 'code.function'.</param>
/// <param name="NormalizedSql">Optional pre-ring normalized SQL from 'db.statement' or 'db.query.text' (zero raw literals).</param>
/// <param name="HttpMethod">Optional HTTP method from 'http.request.method'.</param>
/// <param name="HttpRoute">Optional HTTP route or path from 'http.route' or 'url.path'.</param>
public sealed record WorkshopSpan(
    OtelTraceId TraceId,
    OtelSpanId SpanId,
    OtelSpanId? ParentSpanId,
    string ServiceName,
    string Name,
    long StartUnixNano,
    long EndUnixNano,
    string? CodeFilePath,
    int? CodeLineNumber,
    string? CodeFunctionName,
    string? NormalizedSql,
    string? HttpMethod,
    string? HttpRoute)
{
    /// <summary>Span duration in milliseconds, clamped to non-negative.</summary>
    public double DurationMs => EndUnixNano > StartUnixNano ? (EndUnixNano - StartUnixNano) / 1_000_000.0 : 0.0;

    /// <summary>Formats the handler source location as 'file:line:function' (omitting absent parts), or null when no code location was reported.</summary>
    /// <returns>The formatted location, or null.</returns>
    public string? HandlerLocation()
    {
        if (string.IsNullOrWhiteSpace(CodeFilePath))
        {
            return string.IsNullOrWhiteSpace(CodeFunctionName) ? null : CodeFunctionName.Trim();
        }

        var location = CodeFilePath.Trim();
        if (CodeLineNumber is > 0)
        {
            location = $"{location}:{CodeLineNumber.Value.ToString(CultureInfo.InvariantCulture)}";
        }

        if (!string.IsNullOrWhiteSpace(CodeFunctionName))
        {
            location = $"{location}:{CodeFunctionName.Trim()}";
        }

        return location;
    }
}
