using System.Text.Json.Serialization;
using Aw.Sindri.Core.FixProofs;

namespace Aw.Sindri.Core.Boards;

/// <summary>Proof status of active cards. Public reports carry only totals.</summary>
public sealed record BoardProofNumbers(int Proven, int Unproven, int Stale, int WithMetricDelta, int SubjectivePending,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ProofOutcome>? TopOutcomes)
{
    /// <summary>Cards the owner exempted at the commit they stand at. They are not in <see cref="Unproven"/>.</summary>
    public int Exempt { get; init; }
}
