namespace Aw.Sindri.Features.WriteSelfHealDraft;

/// <summary>'sindri self-heal draft': the failure Tier-1 self-heal could not fix, as it read on standard input.</summary>
/// <param name="Failure">The failure text, not yet scrubbed.</param>
public sealed record WriteSelfHealDraftRequest(string Failure);
