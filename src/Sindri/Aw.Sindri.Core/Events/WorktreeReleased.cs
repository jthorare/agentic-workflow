using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Events;

/// <summary>A tracked worktree was removed.</summary>
/// <param name="Worktree">The worktree.</param>
public sealed record WorktreeReleased(WorktreeId Worktree);
