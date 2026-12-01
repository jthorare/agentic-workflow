using Aw.Sindri.Features.PostOwnerReview;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/post (PR review page spec §8.3); the PR comes from the route.</summary>
/// <param name="Head">The head sha the reviewer read (40 hex digits).</param>
/// <param name="Verdict">approve or request-changes.</param>
/// <param name="Body">The review's text; required for request-changes.</param>
/// <param name="RetryKey">The caller's idempotency key: a retry with it posts once.</param>
internal sealed record OwnerReviewBody(string Head, string Verdict, string Body, string RetryKey)
{
    /// <summary>The request for the route's PR.</summary>
    /// <param name="owner">The repository owner.</param>
    /// <param name="repo">The repository name.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>The request.</returns>
    internal PostOwnerReviewRequest ToRequest(string owner, string repo, int number) => new(owner, repo, number, Head, Verdict, Body, RetryKey);
}
