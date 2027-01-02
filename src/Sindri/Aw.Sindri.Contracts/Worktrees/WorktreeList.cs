namespace Aw.Sindri.Contracts.Worktrees;

/// <summary>GET /sindri/worktrees.</summary>
/// <param name="Worktrees">Tracked ones first, then the ones nobody tracks.</param>
/// <param name="Cap">How many tracked worktrees one repo may hold; null when not served.</param>
/// <param name="PendingRepos">Repos the server has not listed yet; null when none or when not served.</param>
/// <param name="UnreadRepos">Repos whose untracked worktrees could not be listed in time. Null when none or when not served.</param>
public sealed record WorktreeList(
    IReadOnlyList<WorktreeView> Worktrees,
    int? Cap = null,
    IReadOnlyList<string>? UnreadRepos = null,
    IReadOnlyList<string>? PendingRepos = null);
