namespace Aw.Sindri.Core.Worktrees;

/// <summary>What the disk and git say about one worktree.</summary>
/// <param name="Exists">The folder is still there.</param>
/// <param name="Dirty">It has uncommitted or untracked files, or a git status that could not be read (so it is never reclaimed).</param>
/// <param name="Merged">Its branch has commits of its own and they came into the repo's main branch through a merge commit. A branch that only moved onto a newer commit of main (a fast-forward, a rebase with no work) is not merged.</param>
public sealed record WorktreeState(bool Exists, bool Dirty, bool Merged)
{
    /// <summary>A sweep may remove it: the folder is there, it is clean and its branch is merged. Never by age.</summary>
    public bool Reclaimable => Exists && !Dirty && Merged;

    /// <summary>The folder is gone but the record stays: the next sweep or remove clears it.</summary>
    public bool Missing => !Exists;
}
