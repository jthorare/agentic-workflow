using System.Text.Json.Serialization;

namespace Aw.Sindri.Infrastructure.Workshop.Otel;

/// <summary>Source-generated JSON context for the third-party OTLP/HTTP JSON traces wire format.</summary>
[JsonSerializable(typeof(OtlpWireRequest))]
internal sealed partial class OtlpJsonContext : JsonSerializerContext;
