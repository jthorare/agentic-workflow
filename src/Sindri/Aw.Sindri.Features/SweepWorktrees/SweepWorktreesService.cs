using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.SweepWorktrees;

/// <summary>
/// Reclaims worktrees that are done: tracked, the folder is there, nothing is uncommitted or untracked, and either the branch has commits of its own that came into the repo's main branch through a merge
/// commit (a branch that only moved onto main has no work and is kept) or its bound PR is recorded as merged and HEAD sits on that PR's merged head commit (issue 5336; any commit added after the merge keeps it).
/// Never by age, never forced: without Apply it only lists them; with Apply each goes through the same checks as 'sindri worktree remove', so a tree that turned dirty or holds unpushed commits is kept
/// (SND-WT-004) and reported in Skipped. Untracked worktrees are listed by 'worktree list' and never swept. A person only. A tracked record whose folder is gone is dropped on Apply.
/// </summary>
/// <param name="access">The caller and repo checks.</param>
/// <param name="worktrees">Removes through the strategy that made it.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The disk and git reads.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
/// <param name="pulls">The merged PR head commits from stored PR records (issue 5336).</param>
internal sealed class SweepWorktreesService(WorktreeAccess access, ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector, IWorktreeTracking tracking, IWorktreePulls pulls) : IService<SweepWorktreesRequest, SweepWorktreesResponse>
{
    public async ValueTask<Result<SweepWorktreesResponse>> Handle(SweepWorktreesRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (caller.Value.Class != CallerClass.Human)
        {
            return SindriErrors.AuthRefused.With("sweeping worktrees is for the person: run 'sindri worktree sweep' in a terminal");
        }

        var repo = request.Repo is null ? null : await access.Repo(request.Repo, caller.Value, cancellationToken).ConfigureAwait(false);
        if (repo is { IsError: true } failed)
        {
            return failed.Error;
        }

        var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var name = repo?.Value.Name;
        var tracked = loaded.Value.Where(w => name is null || string.Equals(w.Repo, name, StringComparison.Ordinal)).ToList();
        return await Sweep(tracked, request.Apply, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<SweepWorktreesResponse>> Sweep(List<ManagedWorktree> tracked, bool apply, CancellationToken cancellationToken)
    {
        var mergedHeads = await pulls.MergedHeads(tracked, cancellationToken).ConfigureAwait(false);
        var reclaimed = new List<WorktreeView>();
        var skipped = new List<SweepSkip>();
        foreach (var worktree in tracked)
        {
            var mergedHead = mergedHeads.GetValueOrDefault(worktree.Ref);
            var state = await InspectWithPull(worktree, mergedHead, cancellationToken).ConfigureAwait(false);
            if (state.Missing && apply)
            {
                var dropped = await Forget(worktree, cancellationToken).ConfigureAwait(false);
                if (dropped is not null)
                {
                    return dropped;
                }
            }

            if (!state.Reclaimable)
            {
                continue;
            }

            var kept = apply ? await Remove(worktree, mergedHead, cancellationToken).ConfigureAwait(false) : null;
            if (kept is null)
            {
                if (apply && await Forget(worktree, cancellationToken).ConfigureAwait(false) is { } dropped)
                {
                    return dropped;
                }

                reclaimed.Add(WorktreeAccess.View(worktree, state));
            }
            else
            {
                skipped.Add(new SweepSkip(worktree.Ref, kept.Code, kept.Message));
            }
        }

        return new SweepWorktreesResponse(apply, reclaimed, skipped);
    }

    private async ValueTask<WorktreeState> InspectWithPull(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken)
    {
        var state = await inspector.Inspect(worktree, cancellationToken).ConfigureAwait(false);
        return !state.Missing && !state.Merged && await WorktreeMergedHead.Matches(inspector, worktree.Path, mergedHead, cancellationToken).ConfigureAwait(false)
            ? state with { Merged = true }
            : state;
    }

    private async ValueTask<Error?> Remove(ManagedWorktree worktree, string? mergedHead, CancellationToken cancellationToken)
    {
        if (await inspector.HeldBy(worktree.Path, cancellationToken).ConfigureAwait(false) is { } holder)
        {
            return SindriErrors.WorktreeInUse.With($"{holder} still works in {worktree.Path}");
        }

        if (!await WorktreeMergedHead.Matches(inspector, worktree.Path, mergedHead, cancellationToken).ConfigureAwait(false)
            && await inspector.Unpushed(worktree, cancellationToken).ConfigureAwait(false) is { } unpushed)
        {
            return SindriErrors.WorktreeDirty.With($"{worktree.Path} was left as it is: {unpushed}");
        }

        var removed = await worktrees.Remove(worktree.Path, cancellationToken).ConfigureAwait(false);
        return removed.IsError ? removed.Error : null;
    }

    private async ValueTask<Error?> Forget(ManagedWorktree worktree, CancellationToken cancellationToken)
    {
        var dropped = await registry.Remove(worktree, cancellationToken).ConfigureAwait(false);
        if (dropped.IsError)
        {
            return dropped.Error;
        }

        await tracking.Release(worktree, cancellationToken).ConfigureAwait(false);
        return null;
    }
}
