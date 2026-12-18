namespace Aw.Sindri.Core.Reviews.Readiness;

/// <summary>The pull request a reading was pinned to.</summary>
/// <param name="RepoId">The repository's immutable forge id.</param>
/// <param name="Link">The pull request's link.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="BaseRef">The base branch.</param>
/// <param name="BaseTip">The base tip when the reading started.</param>
/// <param name="MergeBase">The merge base, or null when it couldn't be read.</param>
/// <param name="Head">The head when the reading started.</param>
/// <param name="Open">Whether the pull request is open.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="Mergeable">Whether it merges cleanly; null while the forge computes.</param>
public sealed record ObservedPullTarget(long RepoId, string Link, int Number, string BaseRef, string BaseTip, string? MergeBase, string Head, bool Open, bool Draft, bool? Mergeable);
