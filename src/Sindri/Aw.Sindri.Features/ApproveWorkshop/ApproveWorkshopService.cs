using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.ApproveWorkshop;

/// <summary>Keeps the owner's approval of the steps they read. The file is read again: when its steps are no longer the ones the hash names, nothing is approved.</summary>
/// <param name="callers">The caller.</param>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="files">Reads the repo's file.</param>
/// <param name="approvals">Keeps the approval.</param>
/// <param name="clock">The time of the approval.</param>
internal sealed class ApproveWorkshopService(ICallerContextAccessor callers, WorkshopWorktrees worktrees, IWorkshopFiles files, IWorkshopApprovals approvals, TimeProvider clock) : IService<ApproveWorkshopRequest, WorkshopApproval>
{
    public async ValueTask<Result<WorkshopApproval>> Handle(ApproveWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "approving the steps that start a repo's app") is { } refused)
        {
            return refused;
        }

        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var plan = await files.Read(found.Value.Worktree, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        return string.Equals(plan.Value.Hash, request.Hash, StringComparison.Ordinal)
            ? await approvals.Keep(new WorkshopApproval(found.Value.Repo, found.Value.Root, plan.Value.Hash, clock.GetUtcNow(), callers.Current?.Actor ?? "human"), cancellationToken).ConfigureAwait(false)
            : SindriErrors.WorkshopChanged.With("the steps or a settings file are no longer the ones you read (fix: sindri workshop show)");
    }
}
