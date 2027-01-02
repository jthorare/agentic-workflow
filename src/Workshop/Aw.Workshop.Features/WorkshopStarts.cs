using Aw.Kernel;
using Aw.Workshop.Core;

namespace Aw.Workshop.Features;

/// <summary>Starts a checkout's app: it reads the file once, looks for a person's approval of what it read, and starts those same steps. It makes no difference who asks.</summary>
/// <param name="files">Reads the repo's file.</param>
/// <param name="origins">Says where the checkout's commits come from.</param>
/// <param name="approvals">What a person approved.</param>
/// <param name="runner">Starts the steps.</param>
internal sealed class WorkshopStarts(IWorkshopFiles files, IWorkshopOrigins origins, IWorkshopApprovals approvals, IWorkshopRunner runner) : IWorkshopStarts
{
    /// <summary>Starts the app and returns at once.</summary>
    /// <param name="target">The checkout.</param>
    /// <param name="cancellationToken">Cancels the reads before the start.</param>
    /// <returns>The run, or why nothing was started.</returns>
    public async ValueTask<Result<WorkshopRun>> Start(WorkshopTarget target, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(target);
        var plan = await files.Read(target.Worktree, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        var origin = await origins.Of(target, cancellationToken).ConfigureAwait(false);
        var approval = await approvals.Find(target, plan.Value.Hash, origin, cancellationToken).ConfigureAwait(false);
        if (approval.IsError)
        {
            return approval.Error;
        }

        var approved = ApprovedWorkshop.Of(target, plan.Value, origin, approval.Value);
        return approved.IsError ? approved.Error : runner.Start(approved.Value);
    }
}
