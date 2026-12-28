using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshop;

/// <summary>Reads a checkout's steps and their approval.</summary>
internal sealed class GetWorkshopService(WorkshopWorktrees worktrees, IWorkshopFiles files, IWorkshopApprovals approvals) : IService<GetWorkshopRequest, GetWorkshopResponse>
{
    public ValueTask<Result<GetWorkshopResponse>> Handle(GetWorkshopRequest request, CancellationToken cancellationToken)
    {
        _ = (worktrees, files, approvals);
        throw new NotSupportedException();
    }
}
