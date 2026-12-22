namespace Aw.Sindri.Core.Boards;

/// <summary>The files one active worktree changed against its base.</summary>
/// <param name="Worktree">The worktree's unique id ('wt_' and 12 hex digits), never its display name: two trees may share a name, and the rules pair trees by this key.</param>
/// <param name="Files">Repo-relative paths with '/' separators; null counts as none.</param>
public sealed record WorktreeChangeSet(string Worktree, IReadOnlyList<string> Files);
