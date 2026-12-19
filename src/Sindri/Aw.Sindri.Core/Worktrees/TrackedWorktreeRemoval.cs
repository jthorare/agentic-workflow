using Aw.Kernel;
using Aw.Sindri.Core.Commands;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Removes one tracked worktree, never forced: the one sequence 'sindri worktree remove' and the 'board_settle' block share. It checks no caller; whoever calls it has. A process that still works inside the
/// tree is SND-WT-007; uncommitted or untracked files are SND-WT-004 with the status lines, unpushed commits SND-WT-004 with their count, and the tree stays as it is. The record is dropped only after the
/// tree is gone; a tree whose folder is gone already only loses its record. Once the tree is gone the record and the boards follow also for a caller that went away meanwhile (issue 5497):
/// a remove is never left half done.
/// </summary>
/// <param name="worktrees">Removes through the strategy that made it.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The live-process scan, the unpushed commits and the status lines.</param>
/// <param name="gate">The command gate, taken around the mark and around the record's drop only.</param>
/// <param name="removals">The trees a remove is working on.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
public sealed class TrackedWorktreeRemoval(ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, IWorktreeTracking tracking, ICommandGate gate, WorktreeRemovals removals)
{
    /// <summary>Removes <paramref name="worktree"/> and its record.</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>Success, or why the tree was left as it is.</returns>
    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken) =>
        Remove(worktree, mergedHead: null, cancellationToken);

    /// <summary>Removes <paramref name="worktree"/> and its record; when <paramref name="mergedHead"/> matches HEAD (issue 5336), commits already in that merged PR do not count as unpushed.</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="mergedHead">The merged PR's head commit sha, or null.</param>
    /// <param name="cancellationToken">Cancels the git or clove calls.</param>
    /// <returns>Success, or why the tree was left as it is.</returns>
    public async ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        ArgumentNullException.ThrowIfNull(gate);
        ArgumentNullException.ThrowIfNull(removals);
        if (await inspector.HeldBy(worktree.Path, cancellationToken).ConfigureAwait(false) is { } holder)
        {
            return SindriErrors.WorktreeInUse.With($"{holder} still works in {worktree.Path}; end it first");
        }

        var matchedMergedHead = await WorktreeMergedHead.Matches(inspector, worktree.Path, mergedHead, cancellationToken).ConfigureAwait(false);
        if (!matchedMergedHead && await inspector.Unpushed(worktree, cancellationToken).ConfigureAwait(false) is { } unpushed)
        {
            return SindriErrors.WorktreeDirty.With($"{worktree.Path} was left as it is: {unpushed}");
        }

        var removed = await worktrees.Remove(worktree.Path, matchedMergedHead, cancellationToken).ConfigureAwait(false);
        if (removed.IsError)
        {
            var summary = removed.Error.Code == SindriErrors.WorktreeDirty.Code ? await inspector.StatusSummary(worktree.Path, cancellationToken).ConfigureAwait(false) : string.Empty;
            return summary.Length > 0 ? SindriErrors.WorktreeDirty.With($"{worktree.Path} has changes and was left as it is:\n{summary}") : removed.Error;
        }

        // why: the tree is gone; a caller that left meanwhile must not leave its record behind
        var dropped = await registry.Remove(worktree, CancellationToken.None).ConfigureAwait(false);
        if (dropped.IsError)
        {
            return dropped.Error;
        }

        await tracking.Release(worktree, CancellationToken.None).ConfigureAwait(false);
        return Unit.Value;
    }
}
