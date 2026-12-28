namespace Aw.Sindri.Features.ListWorktrees;

/// <summary>
/// How long the list waits for the disk and git (issue 5497). A tree is read by several git calls, each of which may take its full 30 s when git doesn't answer; read one after another, a few such trees
/// kept the list silent for minutes. So each tree gets one limit, and a few trees are read at a time.
/// </summary>
/// <param name="PerTree">The longest the list waits for one tree's state, and for one repo's untracked trees.</param>
/// <param name="Whole">The longest the list waits for all of them together: many trees that don't answer must not add their limits up.</param>
/// <param name="Parallel">How many trees are read at a time; with several repos each gets an equal share, and at least 2.</param>
internal sealed record WorktreeReadLimits(TimeSpan PerTree, TimeSpan Whole, int Parallel)
{
    /// <summary>10 s a tree (a status of a 27,000-file checkout takes about 1 s), 20 s for the whole list, 4 trees at a time.</summary>
    internal static WorktreeReadLimits Default { get; } = new(TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20), 4);
}
