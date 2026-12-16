using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Worktrees;

namespace Aw.Sindri.Features.RemoveWorktree;

/// <summary>
/// Removes one tracked worktree, never forced. It takes a worktree id only: a path is SND-WT-001 and an id nobody tracks SND-WT-006. A session may remove only a worktree it made in its own repo (SND-AUTH-002);
/// a process that still works inside the tree is SND-WT-007; uncommitted, untracked or unpushed work is SND-WT-004 with the status lines, and the tree stays as it is. The record is dropped only after the tree is gone.
/// </summary>
/// <param name="access">The caller checks.</param>
/// <param name="worktrees">Removes through the strategy that made it.</param>
/// <param name="registry">The tracked worktrees.</param>
/// <param name="inspector">The live-process scan and the status lines.</param>
internal sealed class RemoveWorktreeService(WorktreeAccess access, ILaunchWorktrees worktrees, IWorktreeRegistry registry, IWorktreeInspector inspector) : IService<RemoveWorktreeRequest, RemovedManagedWorktree>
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

        var worktree = (await registry.List(cancellationToken).ConfigureAwait(false)).FirstOrDefault(w => string.Equals(w.Ref, request.WorktreeId, StringComparison.Ordinal));
        if (worktree is null)
        {
            return SindriErrors.WorktreeUnknown.With($"{request.WorktreeId} is not a tracked worktree (fix: sindri worktree list)");
        }

        if (WorktreeAccess.MayTouch(worktree, caller.Value) is { } refused)
        {
            return refused;
        }

        if (await inspector.HeldBy(worktree.Path, cancellationToken).ConfigureAwait(false) is { } holder)
        {
            return SindriErrors.WorktreeInUse.With($"{holder} still works in {worktree.Path}; end it first");
        }

        var removed = await worktrees.Remove(worktree.Path, cancellationToken).ConfigureAwait(false);
        if (removed.IsError)
        {
            var summary = removed.Error.Code == SindriErrors.WorktreeDirty.Code ? await inspector.StatusSummary(worktree.Path, cancellationToken).ConfigureAwait(false) : string.Empty;
            return summary.Length > 0 ? SindriErrors.WorktreeDirty.With($"{worktree.Path} has changes and was left as it is:\n{summary}") : removed.Error;
        }

        await registry.Remove(worktree, cancellationToken).ConfigureAwait(false);
        return new RemovedManagedWorktree(worktree.Ref, worktree.Path);
    }
}
