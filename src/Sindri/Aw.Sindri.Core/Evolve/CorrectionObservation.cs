namespace Aw.Sindri.Core.Evolve;

/// <summary>
/// Where one finding was seen: a rebase keeps the head's content but moves the merge base, so the merge base and diff digest are part of it.
/// Two outcomes with the same observation are one outcome seen twice (a retry or a repeated comment).
/// </summary>
/// <param name="RepoId">The repo's immutable forge id, not its owner and name.</param>
/// <param name="Pr">The pull request number.</param>
/// <param name="HeadSha">The final head the receipt was written at.</param>
/// <param name="MergeBase">The merge base at that head.</param>
/// <param name="DiffDigest">The digest of the reviewed diff.</param>
/// <param name="FindingId">The finding's id in the receipt.</param>
internal sealed record CorrectionObservation(long RepoId, int Pr, string HeadSha, string MergeBase, string DiffDigest, string FindingId);
