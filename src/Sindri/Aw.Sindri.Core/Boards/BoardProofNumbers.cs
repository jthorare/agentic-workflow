using System.Text.Json.Serialization;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Boards;

/// <summary>Proof status of active cards. Public reports carry only totals.</summary>
public sealed record BoardProofNumbers(int Proven, int Unproven, int Stale, int WithMetricDelta, int SubjectivePending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ProofOutcome>? TopOutcomes);
