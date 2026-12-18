namespace Aw.Forge.Core.Pulls;

/// <summary>The pull request a reading was pinned to. Ids are the forge's immutable ones, not names that can be renamed.</summary>
/// <param name="RepoId">The base repository's immutable id (GitHub: repository.id).</param>
/// <param name="Host">The forge host.</param>
/// <param name="Owner">The owner, as the link named it.</param>
/// <param name="Repo">The repository name, as the link named it.</param>
/// <param name="Number">The pull request number.</param>
/// <param name="BaseRef">The base branch name.</param>
/// <param name="BaseTip">The base branch's tip commit when the reading started.</param>
/// <param name="MergeBase">The merge base of <paramref name="BaseTip"/> and <paramref name="Head"/>, or null when it could not be read (then a gap says why).</param>
/// <param name="Head">The head commit when the reading started.</param>
/// <param name="Status">Open, closed or merged.</param>
/// <param name="Draft">Whether it is a draft.</param>
/// <param name="Mergeable">Whether the forge says it merges cleanly; null while it computes.</param>
public sealed record ObservedTarget(
    long RepoId,
    string Host,
    string Owner,
    string Repo,
    int Number,
    string BaseRef,
    string BaseTip,
    string? MergeBase,
    string Head,
    PullStatus Status,
    bool Draft,
    bool? Mergeable);
