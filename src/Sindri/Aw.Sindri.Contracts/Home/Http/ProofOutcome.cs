namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>One measurement or observable behavior and the evidence for it.</summary>
public sealed record ProofOutcome(
    string Headline, string Metric, string Before, string After, string Delta, string EvidenceRef,
    ProofOutcomeKind Kind, ProofOutcomeShape Shape = ProofOutcomeShape.MetricDelta, string? Unit = null, bool Improved = true);
