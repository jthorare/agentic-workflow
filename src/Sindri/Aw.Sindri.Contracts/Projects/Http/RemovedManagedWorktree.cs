namespace Aw.Sindri.Contracts.Projects.Http;

/// <summary>The worktree is gone and no longer tracked.</summary>
/// <param name="WorktreeId">Its id.</param>
/// <param name="Path">Where it was.</param>
public sealed record RemovedManagedWorktree(string WorktreeId, string Path);
