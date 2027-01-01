using System.Text.Json.Serialization;
using Aw.Sindri.Core.Reviews.Readiness;

namespace Aw.Sindri.Infrastructure.Reviews.Readiness;

/// <summary>The readiness record's, policy file's, receipt's, brief's and proof's JSON context (used through AwJson.CreateOptions). Enums are written by name.</summary>
[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(ReadinessDecision))]
[JsonSerializable(typeof(ReadinessPolicy))]
[JsonSerializable(typeof(ReviewReceipt))]
[JsonSerializable(typeof(ProjectBrief))]
[JsonSerializable(typeof(ProofEntry[]))]
internal sealed partial class ReadinessJsonContext : JsonSerializerContext;
