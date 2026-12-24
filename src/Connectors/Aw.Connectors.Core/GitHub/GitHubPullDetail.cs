namespace Aw.Connectors.Core.GitHub;

/// <summary>What the single-pull-request route says that the issue list does not.</summary>
/// <param name="Merged">True when the pull request was merged.</param>
/// <param name="Draft">True when it is a draft.</param>
/// <param name="MergedAt">When it was merged, or null.</param>
/// <param name="Paths">The paths it changed, at most 300 (three pages of 100); a renamed file lists its new path.</param>
/// <param name="RequestedReviewers">The logins whose review is still requested ('requested_reviewers'; a team request is not a login and is left out); null reads as none.</param>
/// <param name="HeadSha">The head commit ('head.sha'), or null when the reply had none.</param>
/// <param name="Mergeable">'mergeable': false when GitHub found a conflict, null while it has not worked it out (or on a reply without it).</param>
/// <param name="HeadRef">The head branch name ('head.ref'), or null when the reply had none.</param>
/// <param name="Entry">The same pull request as an issue-list entry (title, body, author, dates, comment count), read from the same reply, so a pull request can be re-read with this one call (#4520); null when the reply lacked the fields the cursor needs.</param>
/// <param name="ReviewComments">How many review comments (comments on the diff) the pull request has ('review_comments'); 0 on a reply without it. The issue entry counts conversation comments only.</param>
/// <param name="HeadRepo">The repo the head branch is in ('head.repo.full_name', owner/name): another one than the pull request's for a fork; null when the reply had none (the fork was deleted).</param>
public sealed record GitHubPullDetail(bool Merged, bool Draft, DateTimeOffset? MergedAt, IReadOnlyList<string> Paths, IReadOnlyList<string>? RequestedReviewers = null, string? HeadSha = null, bool? Mergeable = null, string? HeadRef = null, GitHubIssue? Entry = null, string? HeadRepo = null, int ReviewComments = 0);
