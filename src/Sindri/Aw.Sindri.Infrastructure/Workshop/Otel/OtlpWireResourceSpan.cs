namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP JSON ResourceSpans wire shape.</summary>
internal sealed record OtlpWireResourceSpan(
    OtlpWireResource? Resource = null,
    IReadOnlyList<OtlpWireScopeSpan>? ScopeSpans = null,
    IReadOnlyList<OtlpWireScopeSpan>? InstrumentationLibrarySpans = null);
