namespace Aw.Sindri.Contracts.Boards;

/// <summary>One measurement or observable behavior, before and after.</summary>
/// <param name="Headline">What changed, in one line.</param>
/// <param name="Metric">What was measured.</param>
/// <param name="Before">The old value.</param>
/// <param name="After">The new value.</param>
/// <param name="Delta">The difference; empty for an invariant.</param>
/// <param name="EvidenceRef">The file behind it, as the proof names it.</param>
/// <param name="Kind">objective or subjective.</param>
/// <param name="Shape">metricDelta or invariant.</param>
/// <param name="Unit">The values' unit, or null.</param>
/// <param name="Improved">False when the new value is worse.</param>
public sealed record ProofOutcomeView(
    string Headline, string Metric, string Before, string After, string Delta, string EvidenceRef,
    string Kind = "objective", string Shape = "metricDelta", string? Unit = null, bool Improved = true);
