namespace Aw.Sindri.Core.Profile;

/// <summary>The 'worktrees:' key paths a profile sets, for 'profile approve' to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class WorktreeDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(WorktreeSettings? worktrees)
    {
        if (worktrees?.Strategy is { } strategy)
        {
            yield return ("worktrees.strategy", strategy);
        }

        if (worktrees?.Root is { } root)
        {
            yield return ("worktrees.root", root);
        }

        if (worktrees?.KeepAfterRun is { } wait)
        {
            yield return ("worktrees.keep_after_run", wait);
        }
    }
}
