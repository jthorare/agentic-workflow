using Aw.Sindri.Features.SendReview;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/review (issue 3099); the PR comes from the route.</summary>
/// <param name="Verdict">approve, request-changes or comment.</param>
/// <param name="Head">The head sha on the screen.</param>
/// <param name="Send">A new GUID for each press.</param>
/// <param name="Body">The review's text; null for none.</param>
/// <param name="Comments">The line comments; null for none.</param>
internal sealed record ReviewSendBody(string Verdict, string Head, string Send, string? Body = null, IReadOnlyList<SendReviewComment>? Comments = null)
{
    /// <summary>The request for the route's PR.</summary>
    /// <param name="owner">The repository owner.</param>
    /// <param name="repo">The repository name.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>The request.</returns>
    internal SendReviewRequest ToRequest(string owner, string repo, int number) => new(owner, repo, number, Verdict, Head, Send, Body, Comments);
}
