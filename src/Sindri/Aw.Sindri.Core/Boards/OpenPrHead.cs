namespace Aw.Sindri.Core.Boards;

/// <summary>An open PR and the branch it comes from, as a stored PR record says it (issue 5328).</summary>
/// <param name="Repo">The repo (owner/name) the PR is in.</param>
/// <param name="Number">The PR number.</param>
/// <param name="HeadRepo">The repo (owner/name) the head branch is in: another one than <paramref name="Repo"/> for a fork; null when unknown (a record stored before it was kept, a deleted fork).</param>
/// <param name="HeadRef">The head branch, or null when unknown.</param>
public sealed record OpenPrHead(string Repo, int Number, string? HeadRepo, string? HeadRef);
