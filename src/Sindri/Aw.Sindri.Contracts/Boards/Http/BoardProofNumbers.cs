using Aw.Sindri.Contracts.Home.Http;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Proof status of active cards. Public reports carry only totals.</summary>
public sealed record BoardProofNumbers(int Proven, int Unproven, int Stale, int WithMetricDelta, int SubjectivePending,
    IReadOnlyList<ProofOutcome>? TopOutcomes = null)
{
    /// <summary>Cards whose newest commit the owner exempted.</summary>
    public int Exempt { get; init; }
}
