namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>The exact target a project proof is read for.</summary>
/// <param name="RepoId">The repository's immutable forge id.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="BaseTip">The base branch tip the decision is pinned to.</param>
/// <param name="MergeBase">The merge base of the base tip and the head.</param>
/// <param name="Head">The head commit.</param>
/// <param name="DiffDigest">sha256 of the diff from the merge base to the head.</param>
public sealed record ProjectProofRequest(long RepoId, int Number, string BaseTip, string MergeBase, string Head, string DiffDigest);
