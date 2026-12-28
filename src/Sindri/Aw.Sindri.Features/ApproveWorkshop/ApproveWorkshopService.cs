using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.ApproveWorkshop;

/// <summary>Keeps a person's approval.</summary>
internal sealed class ApproveWorkshopService(ICallerContextAccessor callers, WorkshopWorktrees worktrees, IWorkshopFiles files, IWorkshopApprovals approvals, TimeProvider clock) : IService<ApproveWorkshopRequest, WorkshopApproval>
{
    public ValueTask<Result<WorkshopApproval>> Handle(ApproveWorkshopRequest request, CancellationToken cancellationToken)
    {
        _ = (callers, worktrees, files, approvals, clock);
        throw new NotSupportedException();
    }
}
