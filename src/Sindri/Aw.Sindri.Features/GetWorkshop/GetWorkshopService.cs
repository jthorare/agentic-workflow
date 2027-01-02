using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Workshop.Core;

namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>Reads a checkout's steps and their approval; a person or an agent session may.</summary>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="files">Reads the repo's file.</param>
/// <param name="origins">Says where the checkout's commits come from.</param>
/// <param name="approvals">What a person approved.</param>
internal sealed class GetWorkshopService(
    IWorkshopWorktrees worktrees,
    IWorkshopFiles files,
    IWorkshopOrigins origins,
    IWorkshopApprovals approvals) : IService<GetWorkshopRequest, GetWorkshopResponse>
{
    public async ValueTask<Result<GetWorkshopResponse>> Handle(GetWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var target = found.Value;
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

        var previous = approval.Value is null
            ? await approvals.Previous(target, cancellationToken).ConfigureAwait(false)
            : Results.Success<IReadOnlyList<WorkshopStep>?>(value: null);
        if (previous.IsError)
        {
            return previous.Error;
        }

        var settings = plan.Value.SettingsFiles.Select(static f => new WorkshopSettingsView(f.Path, f.Found, f.Names));
        return new GetWorkshopResponse(target.Repo, target.Worktree, plan.Value.Hash, approval.Value is not null, approval.Value, origin.Commit, origin.Doubt,
            plan.Value.Steps, [.. settings], previous.Value);
    }
}
