using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.RemoveWorktree;

/// <summary>
/// Removes one tracked worktree, never forced. It takes a worktree id only: a path is SND-WT-001 and an id nobody tracks SND-WT-006. A session may remove only a worktree it made in its own repo (SND-AUTH-002);
/// a process that still works inside the tree is SND-WT-007; uncommitted or untracked files are SND-WT-004 with the status lines, unpushed commits SND-WT-004 with their count, and the tree stays as it is. The record is dropped only after the tree is gone.
/// </summary>
/// <param name="access">The caller checks.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="removal">Removes the tree, then its record.</param>
/// <param name="tracking">Tells the boards; it never fails the call.</param>
internal sealed class RemoveWorktreeService(WorktreeAccess access, IWorktreeRegistry registry, TrackedWorktreeRemoval removal, IWorktreeTracking tracking) : IService<RemoveWorktreeRequest, RemovedManagedWorktree>
{
    public async ValueTask<Result<RemovedManagedWorktree>> Handle(RemoveWorktreeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = access.Caller();
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (WorktreeNames.LooksLikePath(request.WorktreeId))
        {
            return SindriErrors.WorktreeInvalid.With("a worktree is named by its id ('wt_' and hex, from 'sindri worktree list'), never by a path");
        }

        var loaded = await registry.ReadForWrite(cancellationToken).ConfigureAwait(false);
        if (loaded.IsError)
        {
            return loaded.Error;
        }

        var worktree = loaded.Value.FirstOrDefault(w => string.Equals(w.Ref, request.WorktreeId, StringComparison.Ordinal));
        if (worktree is null)
        {
            return SindriErrors.WorktreeUnknown.With($"{request.WorktreeId} is not a tracked worktree (fix: sindri worktree list)");
        }

        if (WorktreeAccess.MayTouch(worktree, caller.Value) is { } refused)
        {
            return refused;
        }

        var removed = await removal.Remove(worktree, cancellationToken).ConfigureAwait(false);
        if (removed.IsError)
        {
            return removed.Error;
        }

        await tracking.Release(worktree, cancellationToken).ConfigureAwait(false);
        return new RemovedManagedWorktree(worktree.Ref, worktree.Path);
    }
}
