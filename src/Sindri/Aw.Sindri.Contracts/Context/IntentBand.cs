namespace Aw.Sindri.Contracts.Context;

/// <summary>The intent lens.</summary>
/// <param name="Records">Records, as served.</param>
/// <param name="Decisions">Decisions, as served.</param>
/// <param name="Counts">Counts, as served.</param>
public sealed record IntentBand(
    IReadOnlyList<LensRecord> Records,
    IReadOnlyList<LensDecision> Decisions,
    IntentCounts Counts);
