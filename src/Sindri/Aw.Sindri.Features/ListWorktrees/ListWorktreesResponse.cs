using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>The worktrees.</summary>
/// <param name="Worktrees">Tracked ones first, then the ones nobody tracks.</param>
internal sealed record ListWorktreesResponse(IReadOnlyList<WorktreeView> Worktrees);
