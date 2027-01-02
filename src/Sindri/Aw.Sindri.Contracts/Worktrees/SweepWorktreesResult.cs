namespace Aw.Sindri.Contracts.Worktrees;

/// <summary>POST /sindri/worktrees/sweep.</summary>
/// <param name="Applied">True when it removed them.</param>
/// <param name="Reclaimed">The clean, merged worktrees (removed when applied).</param>
/// <param name="Skipped">The worktrees it kept, with why.</param>
public sealed record SweepWorktreesResult(bool Applied, IReadOnlyList<WorktreeView> Reclaimed, IReadOnlyList<SweepSkipView> Skipped);
