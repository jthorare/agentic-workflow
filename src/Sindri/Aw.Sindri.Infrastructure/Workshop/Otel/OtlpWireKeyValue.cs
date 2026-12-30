namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>OTLP JSON KeyValue attribute wire shape.</summary>
internal sealed record OtlpWireKeyValue(string? Key = null, OtlpWireAnyValue? Value = null);
