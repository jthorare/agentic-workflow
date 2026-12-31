using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.SubmitPullReview;

/// <summary>A person submits a pull request review verdict pinned to a head SHA (POST /sindri/reviews/{owner}/{repo}/{number}/submit).</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="ExpectedHead">The pinned 40-character lowercase hex commit SHA.</param>
/// <param name="Verdict">The review verdict: 'approve', 'request_changes' ('request-changes'), or 'comment'.</param>
/// <param name="Body">The review text (required for 'request_changes' and 'comment'; optional for 'approve').</param>
/// <param name="ClientRequestId">Optional caller-supplied idempotency token.</param>
internal sealed record SubmitPullReviewRequest(
    string Owner,
    string Repo,
    int Number,
    string ExpectedHead,
    string Verdict,
    string Body = "",
    string? ClientRequestId = null) : ICommand<SubmitPullReviewResponse>;
