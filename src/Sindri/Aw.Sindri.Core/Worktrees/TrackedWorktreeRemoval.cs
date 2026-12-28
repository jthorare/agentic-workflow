using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Worktrees;

/// <summary>
/// Removes one tracked worktree, never forced: the one sequence 'sindri worktree remove', a sweep and the 'board_settle' block share. It checks no caller; whoever calls it decided who may remove.
/// It runs in three steps (issue 5497; model: specs/tla/WorktreeRemove), and its caller must not hold the command gate:
/// 1. under the gate: the record is still the one the caller decided on and no other remove and no create (<see cref="WorktreeCreations"/>, issue 5975) works on the tree, so the tree is marked (<see cref="WorktreeRemovals"/>);
/// 2. outside the gate: the checks (a process in the tree, unpushed commits), then the strategy's remove. git takes as long as the tree is big and may never end, and meanwhile every other command
///    runs. Nothing here ends it: not a time limit, not the caller and not a stop of the process, because a git that is killed while it deletes leaves a folder without '.git' that nothing can
///    check. A stop (<see cref="ICommandGate.Stopping"/>) answers the caller, and git goes on by itself;
/// 3. under the gate again: the record is dropped and the boards are told.
/// The mark is cleared when the remove ends, however it ends. A process that died took its marks with it: the next remove finds a folder that is gone (and drops the record), a whole tree
/// (and removes it) or a folder without '.git' (SND-WT-004, see <see cref="IWorktreeInspector.Unpushed"/>).
/// </summary>
/// <param name="worktrees">Removes through the strategy that made it.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The live-process scan, the unpushed commits and the status lines.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
/// <param name="gate">The command gate, taken around the mark and around the record's drop only.</param>
/// <param name="removals">The trees a remove is working on.</param>
/// <param name="creations">The folders a create is working on: a tree in one is not removed.</param>
public sealed class TrackedWorktreeRemoval(ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, IWorktreeTracking tracking, ICommandGate gate, WorktreeRemovals removals, WorktreeCreations creations)
{
    private const int DropTries = 3;   // why: the tree is gone by then; three waits of 5 s for the gate, then the record is left for the next remove or sweep

    /// <summary>Removes <paramref name="worktree"/>: a live process in it is SND-WT-007, unpushed commits and changes are SND-WT-004 with the status lines, and a tree another remove works on is SND-WT-007.</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="cancellationToken">Cancels the wait for the gate and the checks. Once git deletes, the remove goes on to its end without it.</param>
    /// <returns>Nothing, or the refusal.</returns>
    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, CancellationToken cancellationToken) =>
        Remove(worktree, mergedHead: null, cancellationToken);

    /// <summary>Removes <paramref name="worktree"/>, treating local commits as safe when its HEAD matches <paramref name="mergedHead"/> (issue 5336).</summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="mergedHead">The merged PR's head commit sha, or null.</param>
    /// <param name="cancellationToken">Cancels the wait for the gate and the checks. Once git deletes, the remove goes on to its end without it.</param>
    /// <returns>Nothing, or the refusal.</returns>
    public ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken) =>
        Remove(worktree, mergedHead, keepIgnored: false, cancellationToken);

    /// <summary>
    /// The remove of a caller that did not name the tree ('board_settle', a sweep): as <see cref="Remove(ManagedWorktree, string, CancellationToken)"/>, and ignored files worth keeping (<see cref="IgnoredFiles"/>) are SND-WT-004 too.
    /// It looks right before git deletes, so a file that appeared since the caller looked keeps the tree (issue 6140).
    /// </summary>
    /// <param name="worktree">The tracked record.</param>
    /// <param name="mergedHead">The merged PR's head commit sha, or null.</param>
    /// <param name="cancellationToken">Cancels the wait for the gate and the checks. Once git deletes, the remove goes on to its end without it.</param>
    /// <returns>Nothing, or the refusal.</returns>
    public ValueTask<Result<Unit>> RemoveKeepingIgnored(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken) =>
        Remove(worktree, mergedHead, keepIgnored: true, cancellationToken);

    private async ValueTask<Result<Unit>> Remove(ManagedWorktree worktree, string? mergedHead, bool keepIgnored, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var id = WorktreeId.From(worktree.Ref);
        if (await Mark(worktree, id, cancellationToken).ConfigureAwait(false) is { } refused)
        {
            return refused;
        }

        try
        {
            var deleted = await Delete(worktree, mergedHead, keepIgnored, cancellationToken).ConfigureAwait(false);
            return deleted.IsError ? deleted.Error : await Drop(worktree).ConfigureAwait(false);
        }
        finally
        {
            removals.End(id);
        }
    }

    /// <summary>
    /// Removes a tree no registry holds, one a workflow run's launch made (issue 5849), after the same checks as <see cref="RemoveKeepingIgnored"/>. It has no record to compare or drop, so it never takes the command gate.
    /// </summary>
    /// <param name="worktree">The tree, described as a record; its id comes from its path.</param>
    /// <param name="mergedHead">The merged PR's head commit sha, or null.</param>
    /// <param name="cancellationToken">Cancels the checks. Once git deletes, the remove goes on to its end without it.</param>
    /// <returns>Nothing, or the refusal of <see cref="Remove(ManagedWorktree, string, CancellationToken)"/>.</returns>
    public async ValueTask<Result<Unit>> RemoveUntracked(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(worktree);
        var id = WorktreeId.From(worktree.Ref);
        if (!removals.TryBegin(id))
        {
            return WorktreeRemovals.Busy(id, removals.Since(id) ?? default);
        }

        try
        {
            return await Delete(worktree, mergedHead, keepIgnored: true, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            removals.End(id);
        }
    }

    // step 1, under the gate: a record another remove dropped meanwhile is SND-WT-006, a tree another remove works on SND-WT-007
    private async ValueTask<Error?> Mark(ManagedWorktree worktree, WorktreeId id, CancellationToken cancellationToken)
    {
        using var held = await gate.Enter(cancellationToken).ConfigureAwait(false);
        if (held is null)
        {
            return SindriErrors.CommandBusy.With(gate.Stopping.IsCancellationRequested
                ? $"the process is stopping; {worktree.Ref} was not touched: remove it again after the next start"
                : $"another command held the command gate for 5 s; {worktree.Ref} was not touched");
        }

        if (removals.Since(id) is { } since)
        {
            return WorktreeRemovals.Busy(id, since);
        }

        var tracked = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (tracked.IsError)
        {
            return tracked.Error;
        }

        if (tracked.Value.FirstOrDefault(w => string.Equals(w.Ref, worktree.Ref, StringComparison.Ordinal)) is not { } current)
        {
            return SindriErrors.WorktreeUnknown.With($"{worktree.Ref} is not a tracked worktree any more: another remove took it");
        }

        if (current != worktree)   // why: the id comes from the path, so a tree made in the same folder since the caller read the record has the same id, and the caller never looked at it
        {
            return SindriErrors.WorktreeInUse.With($"{worktree.Ref} was made again since this remove looked at it ({current.Path}, branch {current.Branch}); the new tree was not touched");
        }

        return Begin(id);
    }

    // why: a create claims under the gate, but a reuse-clean takes its idle tree outside it. So the mark is set first and the claim read after, and the reuse does the same the other way round: one of the two sees the other.
    private Error? Begin(WorktreeId id)
    {
        if (!removals.TryBegin(id))
        {
            return WorktreeRemovals.Busy(id, removals.Since(id) ?? default);
        }

        if (creations.Since(id) is not { } making)
        {
            return null;
        }

        removals.End(id);
        return WorktreeCreations.Busy(id, making);
    }

    // step 2, outside the gate: only this tree is busy
    private async ValueTask<Result<Unit>> Delete(ManagedWorktree worktree, string? mergedHead, bool keepIgnored, CancellationToken cancellationToken)
    {
        if (await Busy(worktree.Path, cancellationToken).ConfigureAwait(false) is { } busy)
        {
            return busy;
        }

        var matchedMergedHead = await WorktreeMergedHead.Matches(inspector, worktree.Path, mergedHead, cancellationToken).ConfigureAwait(false);
        if (!matchedMergedHead && await inspector.Unpushed(worktree, cancellationToken).ConfigureAwait(false) is { } unpushed)
        {
            return SindriErrors.WorktreeDirty.With($"{worktree.Path} was left as it is: {unpushed}");
        }

        if (await LastLook(worktree.Path, keepIgnored, cancellationToken).ConfigureAwait(false) is { } late)
        {
            return late;
        }

        // why: git's own check still guards a tree that became dirty since the checks above; its refusal comes back here
        var removed = await WorktreeRemovals.UntilStop(worktrees.Remove(worktree.Path, matchedMergedHead, CancellationToken.None), worktree.Path, gate.Stopping).ConfigureAwait(false);
        if (removed.IsSuccess)
        {
            return Unit.Value;
        }

        var summary = removed.Error.Code == SindriErrors.WorktreeDirty.Code ? await inspector.StatusSummary(worktree.Path, CancellationToken.None).ConfigureAwait(false) : string.Empty;
        return summary.Length > 0 ? SindriErrors.WorktreeDirty.With($"{worktree.Path} has changes and was left as it is:\n{summary}{MoreLines(removed.Error.Message)}") : removed.Error;
    }

    // why: the last thing before git. It does not count ignored files or processes, and the checks above take long enough for either to appear
    private async ValueTask<Error?> LastLook(string path, bool keepIgnored, CancellationToken cancellationToken)
    {
        if (keepIgnored && await IgnoredFiles.KeptFor(inspector, path, cancellationToken).ConfigureAwait(false) is { } kept)
        {
            return SindriErrors.WorktreeDirty.With(kept);
        }

        return await Busy(path, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Error?> Busy(string path, CancellationToken cancellationToken) =>
        await inspector.HeldBy(path, cancellationToken).ConfigureAwait(false) is not { } holder ? null
        : SindriErrors.WorktreeInUse.With(string.Equals(holder, WorktreeHolders.Unknown, StringComparison.Ordinal)
            ? $"{path} was left as it is: {holder}"
            : $"{holder} still works in {path}; end it first");

    /// <summary>What a refusal says below its first line (an operation under way): a message that puts the status lines in its place keeps that.</summary>
    /// <param name="refusal">The refusal's message.</param>
    /// <returns>From the first line break on, or empty.</returns>
    public static string MoreLines(string refusal)
    {
        var at = refusal.IndexOf('\n', StringComparison.Ordinal);
        return at < 0 ? string.Empty : refusal[at..];
    }

    // step 3, under the gate: the tree is gone, so a caller that left meanwhile must not leave its record behind
    private async ValueTask<Result<Unit>> Drop(ManagedWorktree worktree)
    {
        for (var attempt = 1; attempt <= DropTries; attempt++)
        {
            using var held = await gate.Enter(CancellationToken.None).ConfigureAwait(false);
            if (held is null)
            {
                continue;
            }

            var dropped = await registry.Remove(worktree, CancellationToken.None).ConfigureAwait(false);
            if (dropped.IsError)
            {
                return dropped.Error;
            }

            await tracking.Release(worktree, CancellationToken.None).ConfigureAwait(false);
            return Unit.Value;
        }

        var reason = gate.Stopping.IsCancellationRequested ? "the process is stopping" : "other commands held the command gate";
        return SindriErrors.CommandBusy.With($"{worktree.Path} is removed, but its record {worktree.Ref} is still there: {reason} (fix: sindri worktree remove {worktree.Ref} again, or a sweep)");
    }
}
