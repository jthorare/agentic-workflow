namespace Aw.Sindri.Contracts.Worktrees;

/// <summary>DELETE /sindri/worktrees/{worktreeId}.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Path">Where it was.</param>
public sealed record RemovedWorktree(string WorktreeId, string Path);
