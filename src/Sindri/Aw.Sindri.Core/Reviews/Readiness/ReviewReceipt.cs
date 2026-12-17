namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>
/// An independent review of one exact diff (issue 5222, position 03 produces it): a reviewer session that authored none of the
/// changes reviewed the final diff. Its key must match the decision's target, or it is stale.
/// </summary>
/// <param name="RepoId">The repository's immutable forge id.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="BaseTip">The base tip it reviewed against.</param>
/// <param name="MergeBase">The merge base it reviewed from.</param>
/// <param name="Head">The head it reviewed.</param>
/// <param name="DiffDigest">sha256 of the diff it reviewed.</param>
/// <param name="ReviewerSession">The reviewer's session.</param>
/// <param name="Digest">sha256 of the receipt.</param>
/// <param name="AuthorsVerified">True only when Sindri proved the reviewer session authored no commit in the diff. Until commits name their
/// session (owner question q8), every receipt is false and the decision holds.</param>
/// <param name="Provider">The reviewer launch's agent (claude-code, codex ...), from serve's launch row; null on a receipt older than 03b.</param>
/// <param name="Findings">The findings the reviewer raised, as it stated them (position 03b); null or empty when it sent none.</param>
public sealed record ReviewReceipt(long RepoId, int Number, string BaseTip, string MergeBase, string Head, string DiffDigest, string ReviewerSession, string Digest, bool AuthorsVerified = false, string? Provider = null, IReadOnlyList<ReceiptFinding>? Findings = null);
