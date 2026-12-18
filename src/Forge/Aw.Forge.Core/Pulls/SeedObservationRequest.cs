using Aw.Forge.Core.Refs;

namespace Aw.Forge.Core.Pulls;

/// <summary>
/// Gives a fake or file forge's pull request what a strict observation needs and the world can't invent: the repository's id,
/// the merge base and the base branch's required checks. Without it, Observe reports those parts as unsupported, so a world
/// pull request never reads as a complete, passing observation by default. A move simulates a push that lands while the
/// observation runs: Observe reads the target, applies the move, and reads the target again.
/// </summary>
/// <param name="Pull">The pull request.</param>
/// <param name="RepoId">The repository's immutable id.</param>
/// <param name="MergeBase">The merge base of the base tip and the head.</param>
/// <param name="Required">The required checks; null leaves the policy unknown.</param>
/// <param name="MoveHeadTo">A head the next Observe moves to mid-reading, once; null for none.</param>
/// <param name="MoveBaseTo">A base tip the next Observe moves to mid-reading, once; null for none.</param>
public sealed record SeedObservationRequest(ForgeRef Pull, long RepoId, string MergeBase, IReadOnlyList<RequiredContext>? Required, string? MoveHeadTo = null, string? MoveBaseTo = null);
