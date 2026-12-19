using Aw.Kernel;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.CreateWorktree;

/// <summary>
/// Reuse-clean: re-points an idle tree to a new branch in place of 'git worktree add'. One lock covers the read, the check and the claim, so two requests never take the same tree: the second finds it on a
/// branch that is not merged. The tree must be the caller's, of the repo, made by the profile's strategy, with its folder there, clean and merged (never dirty, never unmerged). A tree already on the branch is
/// answered as it is. Null when none qualifies, the start can't be resolved or git refuses (the old record is put back): the caller then makes a new tree as it always did.
/// </summary>
internal sealed class IdleWorktreeClaim(ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, TimeProvider clock, IWorktreeTracking tracking)
{
    private static readonly SemaphoreSlim _claim = new(1, 1);   // why: read, inspect, record and switch are one step in this process

    internal async ValueTask<Result<WorktreeView>?> Claim((string Repo, string Branch, string Owner) want, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        await _claim.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return null;
            }

            var mine = loaded.Value.Where(w => string.Equals(w.Repo, want.Repo, StringComparison.Ordinal) && string.Equals(w.Owner, want.Owner, StringComparison.Ordinal) && inspector.FolderExists(w.Path)).ToList();
            if (mine.FirstOrDefault(w => string.Equals(w.Branch, want.Branch, StringComparison.Ordinal)) is { } already)
            {
                return WorktreeAccess.View(already, await inspector.Inspect(already, cancellationToken).ConfigureAwait(false));   // why: a re-pointed tree keeps its old folder name, so asking again finds it by branch
            }

            var strategy = await worktrees.Strategy(cancellationToken).ConfigureAwait(false);
            foreach (var idle in mine.Where(w => string.Equals(w.Strategy, strategy, StringComparison.Ordinal)))
            {
                if ((await inspector.Inspect(idle, cancellationToken).ConfigureAwait(false)).Reclaimable)
                {
                    return await Take(idle, want.Branch, start, cancellationToken).ConfigureAwait(false);
                }
            }

            return null;
        }
        finally
        {
            _ = _claim.Release();
        }
    }

    private async ValueTask<Result<WorktreeView>?> Take(ManagedWorktree idle, string branch, Func<CancellationToken, ValueTask<Result<string>>> start, CancellationToken cancellationToken)
    {
        var from = await start(cancellationToken).ConfigureAwait(false);
        if (from.IsError)
        {
            return null;
        }

        var claimed = idle with { Branch = branch, BaseCommit = from.Value, CreatedAt = clock.GetUtcNow() };   // why: a new time makes a new worktree.tracked key, so the boards drop the old branch's PR (issue 5328)
        if ((await registry.Add(claimed, cancellationToken).ConfigureAwait(false)).IsError)
        {
            return null;
        }

        if ((await worktrees.Reuse(idle.Path, branch, from.Value, cancellationToken).ConfigureAwait(false)).IsError)
        {
            _ = await registry.Add(idle, cancellationToken).ConfigureAwait(false);
            return null;
        }

        await tracking.Track(claimed, cancellationToken).ConfigureAwait(false);
        return WorktreeAccess.View(claimed, new WorktreeState(Exists: true, Dirty: false, Merged: false));
    }
}
