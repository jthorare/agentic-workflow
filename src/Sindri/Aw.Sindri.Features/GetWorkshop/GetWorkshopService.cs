using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>Reads a checkout's steps and their approval; a person or an agent session may.</summary>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="files">Reads the repo's file.</param>
/// <param name="approvals">What a person approved.</param>
internal sealed class GetWorkshopService(WorkshopWorktrees worktrees, IWorkshopFiles files, IWorkshopApprovals approvals) : IService<GetWorkshopRequest, GetWorkshopResponse>
{
    public async ValueTask<Result<GetWorkshopResponse>> Handle(GetWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        var (repo, root, worktree) = found.Value;
        var plan = await files.Read(worktree, cancellationToken).ConfigureAwait(false);
        if (plan.IsError)
        {
            return plan.Error;
        }

        var approval = await approvals.Find(repo, root, plan.Value.Hash, cancellationToken).ConfigureAwait(false);
        return approval.IsError ? approval.Error : new GetWorkshopResponse(repo, worktree, plan.Value.Hash, approval.Value is not null, approval.Value, plan.Value.Steps,
            [.. plan.Value.SettingsFiles.Select(static f => new WorkshopSettingsView(f.Path, f.Found, f.Names))]);
    }
}
