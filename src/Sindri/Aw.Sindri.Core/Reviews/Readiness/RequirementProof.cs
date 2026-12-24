namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>Whether one requirement is proven for the target. Only <see cref="RequirementState.Verified"/> satisfies it.</summary>
/// <param name="Requirement">The requirement's key in the scope (REQ-3).</param>
/// <param name="State">Its state for this target.</param>
/// <param name="Owner">Who acts on it next (a lane, a person, a PR).</param>
/// <param name="PullLink">The pull request it is assigned to, when it is assigned elsewhere.</param>
/// <param name="ArtifactDigests">sha256 of each evidence artifact the state rests on.</param>
/// <param name="ReasonCode">A reason code matching [A-Z-]+ (PROOF-MISSING, PROOF-STALE-HEAD ...), null when verified.</param>
/// <param name="Reason">The human text for the reason, null when verified.</param>
public sealed record RequirementProof(string Requirement, RequirementState State, string Owner, string? PullLink, IReadOnlyList<string> ArtifactDigests, string? ReasonCode, string? Reason);
