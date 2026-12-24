namespace Aw.Sindri.Ui.Api.Worktrees;

/// <summary>DELETE /sindri/worktrees/{worktreeId}.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Path">Where it was.</param>
internal sealed record RemovedWorktree(string WorktreeId, string Path);
