using System.Text.Json.Serialization;
using Aw.Sindri.Core.Linear;

namespace Aw.Sindri.Infrastructure.Linear;

/// <summary>Source-generated JSON context for <see cref="FileLinearTriageStore"/>.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StoredLinearTriageState))]
[JsonSerializable(typeof(LinearTriageRecord))]
[JsonSerializable(typeof(LinearTriageReceipt))]
internal sealed partial class LinearTriageJsonContext : JsonSerializerContext;
