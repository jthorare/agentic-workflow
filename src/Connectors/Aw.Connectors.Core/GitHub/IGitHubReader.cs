using Aw.Kernel;

namespace Aw.Connectors.Core.GitHub;

/// <summary>Reads a repo's issues, pull requests and comments changed since a cursor.</summary>
public interface IGitHubReader
{
    /// <summary>Reads the entries of <paramref name="repo"/> changed at or after the cursor, skipping the ones the cursor has seen. Whole pages are read, so slightly more than <paramref name="limit"/> entries can come back.</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="after">Where to start; <see cref="GitHubCursor.From"/> for a first run.</param>
    /// <param name="limit">Stop after the page that brings the run to this many entries.</param>
    /// <param name="before">Keep only entries changed before this instant (exclusive) and stop paging at the first entry at or after it; the cursor advances over the kept entries only. Null is no bound.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The page (a rate limit is a value in it, not an error), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubPullPage>> Issues(string repo, GitHubCursor after, int limit, DateTimeOffset? before, CancellationToken cancellationToken);

    /// <summary>Reads the comments of every issue and pull request of <paramref name="repo"/> changed in [<paramref name="since"/>, <paramref name="until"/>], oldest change first, in whole pages.</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="since">The start (inclusive).</param>
    /// <param name="until">The end (inclusive); the read stops after the page that passes it.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The comments (a rate limit is a value in the page), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubCommentPage>> Comments(string repo, DateTimeOffset since, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Reads the comments of one issue or pull request, oldest first, at most ten pages of 100.</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="number">The issue or pull request number.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The comments (a rate limit is a value in the page), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubCommentPage>> IssueComments(string repo, int number, CancellationToken cancellationToken);

    /// <summary>Reads a pull request's merge state and changed paths (GET /pulls/{n} and /pulls/{n}/files).</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The detail (a rate limit is a value in the result), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, CancellationToken cancellationToken);

    /// <summary>Reads a pull request as above, but when its head commit is <paramref name="knownHead"/> skips GET /pulls/{n}/files (#4645): the detail then has no paths.</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="knownHead">The head commit the caller already holds the paths of; null reads the paths always.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The detail (a rate limit is a value in the result), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubPullDetailRead>> PullRequest(string repo, int number, string? knownHead, CancellationToken cancellationToken);

    /// <summary>Reads who reviewed a pull request and how far it has moved since: each reviewer's latest review (GET /pulls/{n}/reviews, pending ones skipped), then one compare against <paramref name="head"/> per distinct reviewed commit that is not the head.</summary>
    /// <param name="repo">'owner/name'.</param>
    /// <param name="number">The pull request number.</param>
    /// <param name="head">The pull request's head commit.</param>
    /// <param name="cancellationToken">The caller's cancellation.</param>
    /// <returns>The reviews (a rate limit is a value in the result; a compare GitHub answers 404 gives an unknown count), or an error from the Connectors catalogue.</returns>
    public ValueTask<Result<GitHubReviewRead>> PullReviews(string repo, int number, string head, CancellationToken cancellationToken);
}
