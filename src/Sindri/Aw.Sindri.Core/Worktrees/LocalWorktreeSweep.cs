namespace Aw.Sindri.Core.Worktrees;

/// <summary>What a pass over the worktrees under '.claude/worktrees' did, or would do.</summary>
/// <param name="Removed">The finished trees.</param>
/// <param name="Kept">Why each other tree stays, by its real path.</param>
/// <param name="Cleared">The trees that stay and whose build output went, by path.</param>
public sealed record LocalWorktreeSweep(IReadOnlyList<WorktreeView> Removed, IReadOnlyDictionary<string, string> Kept, IReadOnlyList<string> Cleared);
