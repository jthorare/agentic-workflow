namespace Aw.Sindri.Core.Boards;

/// <summary>The files one active worktree changed against its base.</summary>
/// <param name="Worktree">The worktree's name.</param>
/// <param name="Files">Repo-relative paths with '/' separators.</param>
public sealed record WorktreeChangeSet(string Worktree, IReadOnlyList<string> Files);
