using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>
/// Reuse-clean: re-points an idle tree to a new branch in place of 'git worktree add'. One lock covers the read, the check, the switch and the record, so two requests never take the same tree: the second finds it on
/// a branch that is not merged. The tree must be the caller's, of the repo, made by the profile's strategy, with its folder there, clean, merged and with no process working in it (never dirty, never unmerged, never
/// in use). Git switches first and the record changes after, so a failed or cancelled switch leaves the registry as it was and there is nothing to put back. At most <see cref="MaxScanned"/> candidates are inspected, oldest first.
/// A tree already on the branch is answered as it is, under the same base rule as a normal create. Null when none qualifies, the start can't be resolved or git refuses: the caller then makes a new tree as it always did.
/// A tree a remove is deleting (issue 5497) is never taken, and asking for its branch again is SND-WT-007: the remove runs outside the command gate.
/// It runs outside the command gate (issue 5975): the tree it takes is claimed for the switch, so a remove of it is refused meanwhile, and the record is written under the gate.
/// The session bound to a tree is not read here: only a process working in its folder ('HeldBy', Linux only) keeps it.
/// </summary>
internal sealed class IdleWorktreeClaim(ILaunchWorktrees worktrees, IWorktreeInspector inspector, TimeProvider clock, WorktreeCreateClaims claims)
{
    /// <summary>The most candidates one claim inspects: each costs several git calls, and the scan holds the lock.</summary>
    internal const int MaxScanned = 8;

    private static readonly SemaphoreSlim _claim = new(1, 1);   // why: read, inspect, switch and record are one step in this process

    /// <summary>What a request wants: the repo, the branch, who asks and whether the request names its own base.</summary>
    /// <param name="Repo">The profile's repo name.</param>
    /// <param name="Branch">The branch.</param>
    /// <param name="Owner">The caller's actor.</param>
    /// <param name="BaseNamed">True when the request has a base.</param>
    internal sealed record Want(string Repo, string Branch, string Owner, bool BaseNamed);

    internal async ValueTask<Result<WorktreeView>?> Claim(Want want, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        await _claim.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await claims.Tracked(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return null;
            }

            var mine = loaded.Value.Where(w => string.Equals(w.Repo, want.Repo, StringComparison.Ordinal) && string.Equals(w.Owner, want.Owner, StringComparison.Ordinal) && inspector.FolderExists(w.Path))
                .OrderBy(static w => w.CreatedAt).ToList();
            foreach (var same in mine.Where(w => string.Equals(w.Branch, want.Branch, StringComparison.Ordinal)))
            {
                // why: a re-pointed tree keeps its old folder name, so asking again finds it by branch; the folder must really be on it
                if (string.Equals(await inspector.CurrentBranch(same.Path, cancellationToken).ConfigureAwait(false), want.Branch, StringComparison.Ordinal))
                {
                    var id = WorktreeId.From(same.Ref);
                    return claims.Removing(id) is { } since ? WorktreeRemovals.Busy(id, since) : await Again(same, want, start, cancellationToken).ConfigureAwait(false);
                }
            }

            return await Idle(mine, want, start, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _claim.Release();
        }
    }

    private async ValueTask<Result<WorktreeView>?> Idle(List<ManagedWorktree> mine, Want want, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        var strategy = await worktrees.Strategy(cancellationToken).ConfigureAwait(false);
        foreach (var idle in mine.Where(w => string.Equals(w.Strategy, strategy, StringComparison.Ordinal) && !string.Equals(w.Branch, want.Branch, StringComparison.Ordinal) && claims.Removing(WorktreeId.From(w.Ref)) is null).Take(MaxScanned))
        {
            if ((await inspector.Inspect(idle, cancellationToken).ConfigureAwait(false)).Reclaimable && await inspector.HeldBy(idle.Path, cancellationToken).ConfigureAwait(false) is null)
            {
                return await Take(idle, want.Branch, start, cancellationToken).ConfigureAwait(false);
            }
        }

        return null;
    }

    /// <summary>The tree already on the branch. With a named base it is the same tree only when the base is the commit it was made from or its head now, as in a normal create (SND-WT-002 otherwise).</summary>
    private async ValueTask<Result<WorktreeView>?> Again(ManagedWorktree tree, Want want, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        var view = WorktreeAccess.View(tree, await inspector.Inspect(tree, cancellationToken).ConfigureAwait(false));
        if (!want.BaseNamed)
        {
            return view;
        }

        var asked = await start(cancellationToken).ConfigureAwait(false);
        if (asked.IsError)
        {
            return asked.Error;
        }

        var head = await worktrees.BaseOf(tree.Path, "HEAD", cancellationToken).ConfigureAwait(false);
        return string.Equals(asked.Value, tree.BaseCommit, StringComparison.Ordinal) || (head.IsSuccess && string.Equals(head.Value, asked.Value, StringComparison.Ordinal))
            ? view
            : SindriErrors.WorktreeConflict.With($"{tree.Ref} already holds {tree.Branch} from {tree.BaseCommit}, not from {asked.Value}; it is not reset (fix: sindri worktree remove {tree.Ref} first, or pick another branch)");
    }

    private async ValueTask<Result<WorktreeView>?> Take(ManagedWorktree idle, string branch, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        if (!claims.TryTake(idle))
        {
            return null;   // why: another create or a remove works on it; the caller makes a new tree
        }

        try
        {
            // why: the scan read the record before the claim. A tree that was removed and made again, or moved to another branch, since then is not the idle one any more.
            var now = await claims.Tracked(cancellationToken).ConfigureAwait(false);
            if (now.IsError || now.Value.FirstOrDefault(w => string.Equals(w.Ref, idle.Ref, StringComparison.Ordinal)) != idle)
            {
                return null;
            }

            // why: a caller that leaves does not end the switch (only a stop does): a git killed part-way leaves a tree nobody asked for
            var from = await start(cancellationToken).ConfigureAwait(false);
            if (from.IsError || (await worktrees.Reuse(idle.Path, branch, from.Value, claims.Stopping).ConfigureAwait(false)).IsError)
            {
                return null;   // why: nothing was recorded yet, so there is nothing to put back
            }

            var claimed = idle with { Branch = branch, BaseCommit = from.Value, CreatedAt = clock.GetUtcNow() };   // why: a new time makes a new worktree.tracked key, so the boards drop the old branch's PR (issue 5328)
            if (await claims.Track(claimed).ConfigureAwait(false) is { } untracked)
            {
                return untracked;
            }

            return WorktreeAccess.View(claimed, new WorktreeState(Exists: true, Dirty: false, Merged: false));
        }
        finally
        {
            claims.Release(idle.Ref);
        }
    }
}
