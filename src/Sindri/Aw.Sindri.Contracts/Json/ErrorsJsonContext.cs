using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Errors;

namespace Aw.Sindri.Contracts.Json;

/// <summary>The JSON context of the error records. Each area has a context of its own, so a client carries only what it reads.</summary>
[JsonSerializable(typeof(ProblemWire))]
public sealed partial class ErrorsJsonContext : JsonSerializerContext;
