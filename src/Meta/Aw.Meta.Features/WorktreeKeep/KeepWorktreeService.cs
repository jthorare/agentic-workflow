using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Meta.Core.Ports;
using Aw.Meta.Core.Worktrees;

namespace Aw.Meta.Features.WorktreeKeep;

/// <summary>Keeps one worktree from every sweep until it is released (issue 4604).</summary>
/// <param name="config">The team config.</param>
/// <param name="keeper">Locks and unlocks the worktree.</param>
internal sealed class KeepWorktreeService(IMetaConfig config, WorktreeKeeper keeper) : IService<KeepWorktreeRequest, KeepWorktreeResponse>
{
    public async ValueTask<Result<KeepWorktreeResponse>> Handle(KeepWorktreeRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var team = await config.Load(cancellationToken).ConfigureAwait(false);
        if (team.IsError)
        {
            return team.Error;
        }

        if (request.Release)
        {
            var released = await keeper.Release(team.Value, request.Path, cancellationToken).ConfigureAwait(false);
            return released.IsError ? released.Error : new KeepWorktreeResponse(released.Value.Path, Kept: false, Reason: null, released.Value.WasKept, released.Value.PreviousReason);
        }

        var reason = (request.Reason ?? string.Empty).Trim();
        var kept = await keeper.Keep(team.Value, request.Path, reason, cancellationToken).ConfigureAwait(false);
        return kept.IsError ? kept.Error : new KeepWorktreeResponse(kept.Value.Path, Kept: true, reason, kept.Value.WasKept, kept.Value.PreviousReason);
    }
}
