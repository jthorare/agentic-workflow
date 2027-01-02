using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Workshop.Core;

namespace Aw.Sindri.Features.ApproveWorkshop;

/// <summary>Keeps the owner's approval of the steps they read. The file is read again: when its steps are no longer the ones the hash names, nothing is approved.</summary>
/// <param name="callers">The caller.</param>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="files">Reads the repo's file.</param>
/// <param name="origins">Says where the checkout's commits come from.</param>
/// <param name="approvals">Keeps the approval.</param>
/// <param name="clock">The time of the approval.</param>
internal sealed class ApproveWorkshopService(
    ICallerContextAccessor callers,
    IWorkshopWorktrees worktrees,
    IWorkshopFiles files,
    IWorkshopOrigins origins,
    IWorkshopApprovals approvals,
    TimeProvider clock) : IService<ApproveWorkshopRequest, WorkshopApproval>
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

        if (!string.Equals(plan.Value.Hash, request.Hash, StringComparison.Ordinal))
        {
            return WorkshopErrors.WorkshopChanged.With("the steps or a settings file are no longer the ones you read (fix: sindri workshop show)");
        }

        var yes = new WorkshopApproval(found.Value.Repo, found.Value.Root, plan.Value.Hash, clock.GetUtcNow(), callers.Current?.Actor ?? "human");
        var origin = await origins.Of(found.Value, cancellationToken).ConfigureAwait(false);
        if (origin.Doubt is not null)
        {
            if (origin.Commit is null || !string.Equals(origin.Commit, request.Commit, StringComparison.Ordinal))
            {
                return WorkshopErrors.WorkshopChanged.With(
                    "a yes here counts for the commit you saw, and that " +
                    $"isn't this worktree's commit now: {origin.Doubt} (fix: sindri workshop show)");
            }

            yes = yes with { Worktree = found.Value.Worktree, Commit = origin.Commit };
        }

        return await approvals.Keep(yes, plan.Value.Steps, cancellationToken).ConfigureAwait(false);
    }
}
