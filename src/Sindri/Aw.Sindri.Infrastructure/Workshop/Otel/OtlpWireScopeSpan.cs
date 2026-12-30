namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP JSON ScopeSpans wire shape.</summary>
internal sealed record OtlpWireScopeSpan(IReadOnlyList<OtlpWireSpan>? Spans = null);
