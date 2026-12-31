using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for Sources.</summary>
[JsonSerializable(typeof(Sources.IndexStatusView))]
public sealed partial class SourcesJsonContext : JsonSerializerContext;
