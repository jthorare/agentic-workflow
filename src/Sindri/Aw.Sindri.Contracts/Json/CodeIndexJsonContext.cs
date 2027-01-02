using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Json;

/// <summary>Wire types for CodeIndex.</summary>
[JsonSerializable(typeof(CodeIndex.CodeIndexStatusView))]
public sealed partial class CodeIndexJsonContext : JsonSerializerContext;
