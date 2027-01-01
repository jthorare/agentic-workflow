namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP JSON Resource wire shape.</summary>
internal sealed record OtlpWireResource(IReadOnlyList<OtlpWireKeyValue>? Attributes = null);
