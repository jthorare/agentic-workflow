namespace Aw.Context.Core.Records;

/// <summary>What a pull request record carries beside its text (PR review page spec §5.6): who is asked to review it, its head commit and each reviewer's latest reviewed commit.</summary>
/// <param name="RequestedReviewers">The logins whose review is still requested.</param>
/// <param name="HeadSha">The head commit, or null when the source gave none.</param>
/// <param name="Reviews">Each reviewer's latest review; read for open pull requests only.</param>
/// <param name="Mergeable">Whether the forge said the pull request can merge (false is a conflict); null for a record stored before it was kept, or while the forge had not worked it out, which reads as unknown (#4333).</param>
/// <param name="HeadRef">The head branch name, for a project that names branches as sources (#4333); null for a record stored before it was kept.</param>
/// <param name="HeadRepo">The repo (owner/name) the head branch is in, which tells a fork's pull request from one of the same repo (#5328); null for a record stored before it was kept and for a deleted fork, which reads as unknown.</param>
/// <param name="Labels">The label names on the pull request (the Reviews queue shows them); null for a record stored before they were kept.</param>
/// <param name="Comments">The pull request's comments and review comments together (the Reviews queue's count); null for a record stored before it was kept.</param>
public sealed record PullFacts(IReadOnlyList<string> RequestedReviewers, string? HeadSha, IReadOnlyList<ReviewedCommit> Reviews, bool? Mergeable = null, string? HeadRef = null, string? HeadRepo = null, IReadOnlyList<string>? Labels = null, int? Comments = null);
