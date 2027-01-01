using System.Text.Json;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP JSON Span wire shape.</summary>
internal sealed record OtlpWireSpan(
    string? TraceId = null,
    string? SpanId = null,
    string? ParentSpanId = null,
    string? Name = null,
    JsonElement? StartTimeUnixNano = null,
    JsonElement? EndTimeUnixNano = null,
    IReadOnlyList<OtlpWireKeyValue>? Attributes = null);
