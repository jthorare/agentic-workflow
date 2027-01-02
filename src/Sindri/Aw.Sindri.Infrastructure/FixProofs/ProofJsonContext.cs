using System.Text.Json.Serialization;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Infrastructure.FixProofs;

/// <summary>The JSON of the stored checks and proofs (used through AwJson.CreateOptions).</summary>
[JsonSerializable(typeof(FrozenProofCheck))]
[JsonSerializable(typeof(FixProof))]
[JsonSerializable(typeof(ProofVisualBaselineSummary))]
[JsonSerializable(typeof(ProofOutcome))]
[JsonSerializable(typeof(ProofOutcomeKind))]
[JsonSerializable(typeof(ProofOutcomeShape))]
[JsonSerializable(typeof(ProofKind))]
internal sealed partial class ProofJsonContext : JsonSerializerContext;
