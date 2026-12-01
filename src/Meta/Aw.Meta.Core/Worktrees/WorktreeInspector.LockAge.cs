namespace Aw.Meta.Core.Worktrees;

/// <summary>How long a worktree's lock has stood (issue 4604), in its own file to keep the inspector under the file-length limit.</summary>
public sealed partial class WorktreeInspector
{
    // "git worktree lock" writes <repo>/.git/worktrees/<id>/locked once, so that file's time is when the lock was set. The age is a
    // note on the reason and no rule reads it: when git can't name the tree's git directory or the file's time can't be read, the
    // facts stay as they are and the reason is printed with no age.
    private async ValueTask<WorktreeFacts> WithLockAge(Inspection inspection, WorktreeEntry entry, WorktreeFacts facts)
    {
        if (!entry.Locked || entry.Prunable)
        {
            return facts;
        }

        var gitDirectory = await repo.Git(entry.Path, "rev-parse", "--absolute-git-dir").ConfigureAwait(false);
        if (gitDirectory.IsError || gitDirectory.Value.Length == 0)
        {
            return facts;
        }

        var setAt = await files.LockSetAt(gitDirectory.Value, inspection.Cancellation).ConfigureAwait(false);
        return setAt is { } at ? facts with { LockedFor = clock.GetUtcNow() - at } : facts;
    }
}
