namespace Aw.Sindri.Core.Worktrees;

/// <summary>What the last background read of a tree found, and when.</summary>
/// <param name="State">The tree's state.</param>
/// <param name="At">When it was read.</param>
public sealed record WorktreeStateRead(WorktreeState State, DateTimeOffset At);
