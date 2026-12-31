using Aw.Sindri.Features.SubmitPullReview;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/submit.</summary>
/// <param name="ExpectedHead">The pinned 40-character lowercase hex commit SHA.</param>
/// <param name="Verdict">The review verdict ('approve', 'request_changes', or 'comment').</param>
/// <param name="Body">The review text (required for 'request_changes' and 'comment'; optional for 'approve').</param>
/// <param name="ClientRequestId">Optional caller-supplied idempotency token.</param>
internal sealed record SubmitPullReviewBody(string ExpectedHead, string Verdict, string Body = "", string? ClientRequestId = null)
{
    internal SubmitPullReviewRequest ToRequest(string owner, string repo, int number) =>
        new(owner, repo, number, ExpectedHead, Verdict, Body, ClientRequestId);
}
