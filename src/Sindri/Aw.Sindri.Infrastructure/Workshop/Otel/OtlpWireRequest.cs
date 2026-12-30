namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP/HTTP JSON ExportTraceServiceRequest wire payload.</summary>
internal sealed record OtlpWireRequest(IReadOnlyList<OtlpWireResourceSpan>? ResourceSpans = null);
