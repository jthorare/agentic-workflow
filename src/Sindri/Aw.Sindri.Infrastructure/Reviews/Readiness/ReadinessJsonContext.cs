using System.Text.Json.Serialization;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>The readiness record's and policy file's JSON context (used through AwJson.CreateOptions). Enums are written by name.</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(ReadinessDecision))]
[JsonSerializable(typeof(ReadinessPolicy))]
[JsonSerializable(typeof(ReviewReceipt))]
internal sealed partial class ReadinessJsonContext : JsonSerializerContext;
