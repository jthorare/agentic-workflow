namespace Aw.Sindri.Core.Workshop.Chaos;

/// <summary>Deterministic scheduler decision for one intercepted request.</summary>
/// <param name="Disposition">Applied disposition.</param>
/// <param name="TrustTier">Classified D5 trust tier of the request's origin.</param>
/// <param name="Coverage">Whether the resource is covered or <see cref="ResourceCoverage.Uncovered"/>.</param>
/// <param name="MatchedRuleId">Identifier of the matching rule, or null when none matched.</param>
/// <param name="DeliveryCount">Number of upstream sends to perform (0 for drop/refused/queue-full, 1 normal, N duplicated).</param>
/// <param name="AppliedDelayMs">Delay applied in milliseconds.</param>
/// <param name="RefusalReason">Reason when refused or rejected by bounded queue saturation.</param>
public sealed record ChaosOutcome(
    ChaosDisposition Disposition,
    UrlTrustTier TrustTier,
    ResourceCoverage Coverage,
    ChaosRuleId? MatchedRuleId = null,
    int DeliveryCount = 1,
    int AppliedDelayMs = 0,
    string? RefusalReason = null);
