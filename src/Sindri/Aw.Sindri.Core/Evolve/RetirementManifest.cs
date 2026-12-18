using System.Collections.Immutable;

namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// The versioned rollout record for one reviewed toolkit change (issue 5222, plan position 12): the change, the revision it replaces and that revision's
/// graph, which revision is active, the stage and the fixtures that must survive a revert. Every transition makes a new version; the proposal's own
/// <see cref="ProposalState"/> is never changed by it.
/// </summary>
/// <param name="Version">Starts at 1; each transition adds 1.</param>
/// <param name="Proposal">The proposal the change came from.</param>
/// <param name="ReviewedChange">The reviewed commit.</param>
/// <param name="CandidateRevision">The toolkit revision with the change.</param>
/// <param name="PinnedRevision">The revision it replaces, restored on a revert or a pause.</param>
/// <param name="PinnedGraph">The graph spec at the pinned revision, as JSON, so the old graph replays after a restore.</param>
/// <param name="ActiveRevision">The revision runs use now.</param>
/// <param name="Stage">The stage.</param>
/// <param name="ApprovedBy">The owner who approved the canary, or null before that.</param>
/// <param name="StartedAt">When the canary started (or the record was made, before that).</param>
/// <param name="Fixtures">The regression fixtures; a revert keeps every one.</param>
internal sealed record RetirementManifest(
    int Version,
    ProposalId Proposal,
    string ReviewedChange,
    string CandidateRevision,
    string PinnedRevision,
    string PinnedGraph,
    string ActiveRevision,
    RolloutStage Stage,
    string? ApprovedBy,
    DateTimeOffset StartedAt,
    ImmutableArray<string> Fixtures);
