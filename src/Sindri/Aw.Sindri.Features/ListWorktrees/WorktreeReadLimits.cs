namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// How long the list waits for the disk and git (issue 5497). A tree is read by several git calls, each of which may take its full 30 s when git doesn't answer; read one after another, a few such trees
/// kept the list silent for minutes. So each tree gets one limit, and a few trees are read at a time.
/// </summary>
/// <param name="PerTree">The longest the list waits for one tree's state, and for one repo's untracked trees.</param>
/// <param name="Parallel">How many trees are read at a time.</param>
internal sealed record WorktreeReadLimits(TimeSpan PerTree, int Parallel)
{
    /// <summary>10 s a tree (a status of a 27,000-file checkout takes about 1 s), 4 trees at a time.</summary>
    internal static WorktreeReadLimits Default { get; } = new(TimeSpan.FromSeconds(10), 4);
}
