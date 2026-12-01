using Aw.Connectors.Core;
using Aw.Connectors.Core.GitHub;
using Aw.Kernel;
using Aw.Kernel.Services;

namespace Aw.Connectors.Features.PullGitHub;

/// <summary>
/// Reads the issue list, then the comments of the entries (one repo-wide read from the cursor to the newest entry, and one read for an entry whose
/// older comments the repo-wide read did not reach), each pull request's detail and, for an open one, who reviewed it and how far it has moved since (spec 5.6). Only the entries the cursor returns, the ones changed since the last read, are enriched, so an unchanged pull request costs no review or compare request. A rate limit in a later read cuts the run before the entry it hit, and the
/// cursor stops there, so the entry comes again complete.
/// </summary>
internal sealed class PullGitHubService(IGitHubReader reader) : IService<PullGitHubRequest, PullGitHubResponse>
{
    public async ValueTask<Result<PullGitHubResponse>> Handle(PullGitHubRequest request, CancellationToken cancellationToken)
    {
        var page = await reader.Issues(request.Repo, request.After, request.Limit, request.Before, cancellationToken).ConfigureAwait(false);
        if (page.IsError)
        {
            return page.Error;
        }

        var issues = page.Value.Items;
        var grouped = await RepoComments(request, issues, cancellationToken).ConfigureAwait(false);
        if (grouped.IsError)
        {
            return grouped.Error;
        }

        if (grouped.Value.Limited is { } limited)
        {
            return new PullGitHubResponse([], request.After, limited);
        }

        List<GitHubIssue> done = [];
        List<ConnectorItem> items = [];
        foreach (var issue in issues)
        {
            var one = await Enrich(new EntryScope(request.Repo, request.CommentCap), issue, grouped.Value.Grouped, known: null, cancellationToken).ConfigureAwait(false);
            if (one.IsError)
            {
                return one.Error;
            }

            if (one.Value.Stopped is { } until)
            {
                return new PullGitHubResponse(items, request.After.Advance(done), until);
            }

            done.Add(issue);
            items.Add(GitHubRecords.From(request.Repo, issue, one.Value.Comments, one.Value.Detail, one.Value.Reviews));
        }

        return new PullGitHubResponse(items, page.Value.Next, page.Value.RateLimitedUntil);
    }

    /// <summary>The repo-wide comments grouped by entry number (empty when none are wanted), or the reset time when the rate limit stopped the read.</summary>
    private async ValueTask<Result<RepoCommentRead>> RepoComments(PullGitHubRequest request, IReadOnlyList<GitHubIssue> issues, CancellationToken cancellationToken)
    {
        if (request.CommentCap == 0 || !issues.Any(static i => i.Comments > 0))
        {
            return new RepoCommentRead([], Limited: null);
        }

        var read = await reader.Comments(request.Repo, request.After.UpdatedAt, issues.Max(static i => i.UpdatedAt), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value.RateLimitedUntil is { } limited
            ? new RepoCommentRead([], limited)
            : new RepoCommentRead(read.Value.Items.GroupBy(static c => c.IssueNumber).ToDictionary(static g => g.Key, static g => g.ToList()), Limited: null);
    }

    /// <summary>The repo-wide comment read: the comments by entry number, or when the rate limit stopped it, its reset time.</summary>
    private sealed record RepoCommentRead(Dictionary<int, List<GitHubComment>> Grouped, DateTimeOffset? Limited);

    /// <summary>
    /// Reads one pull request again by number whatever its change time (#4520): the pull request read gives its entry and detail in one reply, then its comments and reviews are read as
    /// <see cref="Handle"/> reads them, so the record comes out the same as a list pull would make it, with what GitHub says now about 'mergeable' and the head branch.
    /// </summary>
    /// <param name="repo">The repo, 'owner/name'.</param>
    /// <param name="number">The pull request's number.</param>
    /// <param name="commentCap">The most comments the record keeps.</param>
    /// <param name="knownHead">The head commit whose changed paths the caller holds: when GitHub still says it, the paths are not read and the item has no path links; null reads them.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The item, or null with the reset time when the rate limit stopped a read, or null with none when the reply lacked the entry's fields.</returns>
    internal async ValueTask<Result<RereadPull>> Reread(string repo, int number, int commentCap, string? knownHead, CancellationToken cancellationToken)
    {
        var pull = await reader.PullRequest(repo, number, knownHead, cancellationToken).ConfigureAwait(false);
        if (pull.IsError)
        {
            return pull.Error;
        }

        if (pull.Value.RateLimitedUntil is { } limited)
        {
            return new RereadPull(Item: null, limited);
        }

        if (pull.Value.Detail is not { Entry: { } issue } detail)
        {
            return new RereadPull(Item: null, Stopped: null);
        }

        var one = await Enrich(new EntryScope(repo, commentCap), issue, [], detail, cancellationToken).ConfigureAwait(false);
        if (one.IsError)
        {
            return one.Error;
        }

        return one.Value.Stopped is { } until
            ? new RereadPull(Item: null, until)
            : new RereadPull(GitHubRecords.From(repo, issue, one.Value.Comments, one.Value.Detail, one.Value.Reviews), Stopped: null);
    }

    private async ValueTask<Result<Enriched>> Enrich(EntryScope scope, GitHubIssue issue, Dictionary<int, List<GitHubComment>> grouped, GitHubPullDetail? known, CancellationToken cancellationToken)
    {
        var comments = grouped.TryGetValue(issue.Number, out var found) ? found : [];
        if (comments.Count < Math.Min(issue.Comments, scope.CommentCap))
        {
            var all = await reader.IssueComments(scope.Repo, issue.Number, cancellationToken).ConfigureAwait(false);
            if (all.IsError)
            {
                return all.Error;
            }

            if (all.Value.RateLimitedUntil is { } limited)
            {
                return new Enriched([], Detail: null, [], limited);
            }

            comments = [.. all.Value.Items];
        }

        var newest = comments.OrderByDescending(static c => c.CreatedAt).ThenByDescending(static c => c.Id).Take(scope.CommentCap);
        var talk = new Enriched([.. newest.OrderBy(static c => c.CreatedAt).ThenBy(static c => c.Id)], Detail: null, [], Stopped: null);
        return issue.IsPullRequest ? await PullFacts(scope.Repo, issue, talk, known, cancellationToken).ConfigureAwait(false) : talk;
    }

    // The single-pull-request read (skipped when the caller already made it), then for an open one with a head the review read; a rate limit in either cuts the entry (nothing of it is kept).
    private async ValueTask<Result<Enriched>> PullFacts(string repo, GitHubIssue issue, Enriched talk, GitHubPullDetail? known, CancellationToken cancellationToken)
    {
        var detail = known;
        if (detail is null)
        {
            var pull = await reader.PullRequest(repo, issue.Number, cancellationToken).ConfigureAwait(false);
            if (pull.IsError)
            {
                return pull.Error;
            }

            if (pull.Value.RateLimitedUntil is { } limited)
            {
                return new Enriched([], Detail: null, [], limited);
            }

            detail = pull.Value.Detail;
        }

        if (detail is not { Merged: false, HeadSha: { Length: > 0 } head } || !string.Equals(issue.State, "open", StringComparison.Ordinal))
        {
            return talk with { Detail = detail };
        }

        var read = await reader.PullReviews(repo, issue.Number, head, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        return read.Value.RateLimitedUntil is { } stopped
            ? new Enriched([], Detail: null, [], stopped)
            : talk with { Detail = detail, Reviews = read.Value.Reviews };
    }

    /// <summary>What reading one pull request again gave: the item, or null with the time the rate limit lifts (or with none when the reply lacked the entry's fields).</summary>
    internal sealed record RereadPull(ConnectorItem? Item, DateTimeOffset? Stopped);

    /// <summary>The repo an entry is in and the most comments its record keeps.</summary>
    private sealed record EntryScope(string Repo, int CommentCap);

    private sealed record Enriched(IReadOnlyList<GitHubComment> Comments, GitHubPullDetail? Detail, IReadOnlyList<ConnectorReview> Reviews, DateTimeOffset? Stopped);
}
