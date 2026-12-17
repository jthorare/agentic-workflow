using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>One worktree as 'sindri worktree' and the MCP tools answer it.</summary>
/// <param name="WorktreeId">The tracked id ('wt_…'); null for a worktree nobody tracks.</param>
/// <param name="Path">The absolute path.</param>
/// <param name="Repo">The profile's repo name.</param>
/// <param name="Branch">The branch it checks out (empty when unknown).</param>
/// <param name="Strategy">'git_worktree' or 'clove'; empty for an untracked one.</param>
/// <param name="Reclaimable">A sweep may remove it: clean, and its branch is merged.</param>
/// <param name="Tracked">The manager made it.</param>
/// <param name="Dirty">It has uncommitted or untracked files.</param>
/// <param name="Merged">Its branch is merged into the repo's main branch.</param>
/// <param name="Missing">The folder is gone; only the record is left.</param>
/// <param name="Owner">The actor that made it; empty for an untracked one.</param>
/// <param name="BaseCommit">The 40-hex commit the tree was made from; null for an untracked one, and from a server that predates it (such a server ignores the base a create names, so 'sindri worktree create --base' fails without it).</param>
public sealed record WorktreeView(WorktreeId? WorktreeId, string Path, string Repo, string Branch, string Strategy, bool Reclaimable, bool Tracked, bool Dirty, bool Merged, bool Missing, string Owner, string? BaseCommit = null);
