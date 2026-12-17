using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>The worktrees.</summary>
/// <param name="Worktrees">Tracked ones first, then the ones nobody tracks.</param>
/// <param name="Cap">How many tracked worktrees one repo may hold (<see cref="WorktreeNames.PerRepoCap"/>, the number 'worktree create' refuses at); a client counts the tracked rows of a repo that are not missing against it, as create does.</param>
internal sealed record ListWorktreesResponse(IReadOnlyList<WorktreeView> Worktrees, int? Cap = null);
