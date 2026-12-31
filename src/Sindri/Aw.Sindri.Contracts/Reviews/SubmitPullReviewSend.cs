namespace Aw.Sindri.Contracts.Reviews;

/// <summary>Body of POST /sindri/reviews/{owner}/{repo}/{number}/submit.</summary>
/// <param name="ExpectedHead">The pinned 40-character lowercase hex commit SHA.</param>
/// <param name="Verdict">The review verdict ('approve', 'request_changes', or 'comment').</param>
/// <param name="Body">The review text (required for 'request_changes' and 'comment'; optional for 'approve').</param>
/// <param name="ClientRequestId">Optional caller-supplied idempotency token.</param>
public sealed record SubmitPullReviewSend(string ExpectedHead, string Verdict, string Body = "", string? ClientRequestId = null);
