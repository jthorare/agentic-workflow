using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.PostOwnerReview;

/// <summary>Post a review as the owner (POST /sindri/reviews/{owner}/{repo}/{number}/post; PR review page spec §8.3, no line comments yet). Human only.</summary>
/// <param name="Owner">The PR's repository owner.</param>
/// <param name="Repo">The PR's repository name.</param>
/// <param name="Number">The PR number.</param>
/// <param name="Head">The head sha the reviewer read: 40 hex digits.</param>
/// <param name="Verdict">approve or request-changes.</param>
/// <param name="Body">The review's text; required for request-changes.</param>
/// <param name="RetryKey">The caller's idempotency key (1 to 64 letters, digits, '.', '_' or '-'): the marker is owner-review:&lt;key&gt;, so a retry posts once.</param>
public sealed record PostOwnerReviewRequest(string Owner, string Repo, int Number, string Head, string Verdict, string Body, string RetryKey) : ICommand<PostOwnerReviewResponse>;
