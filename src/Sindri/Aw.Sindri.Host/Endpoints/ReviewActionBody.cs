using Aw.Sindri.Features.RunReviewAction;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>The body of POST /sindri/reviews/{owner}/{repo}/{number}/action (#5525 R3); the PR comes from the route.</summary>
/// <param name="Command">The shell script with {url}, {number}, {repo}, {head} and {base} in it (1 to 2,000 characters).</param>
/// <param name="Url">The PR's address.</param>
/// <param name="Head">The head branch.</param>
/// <param name="Base">The base branch.</param>
internal sealed record ReviewActionBody(string Command, string Url, string Head, string Base)
{
    /// <summary>The request for the route's PR.</summary>
    /// <param name="owner">The repository owner.</param>
    /// <param name="repo">The repository name.</param>
    /// <param name="number">The PR number.</param>
    /// <returns>The request.</returns>
    internal RunReviewActionRequest ToRequest(string owner, string repo, int number) => new(owner, repo, number, Command, Url, Head, Base);
}
