namespace Aw.Sindri.Features.RemoveWorktree;

/// <summary>The worktree is gone and no longer tracked.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Path">Where it was.</param>
internal sealed record RemovedManagedWorktree(string WorktreeId, string Path);
