using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Features.RemoveWorktree;

/// <summary>Remove a tracked worktree, never forced ('sindri worktree remove'; DELETE /sindri/worktrees/{worktreeId}; MCP worktree_release).</summary>
/// <param name="WorktreeId">The tracked id ('wt_…'); a path is refused.</param>
internal sealed record RemoveWorktreeRequest(string WorktreeId) : ICommand<RemovedManagedWorktree>;
