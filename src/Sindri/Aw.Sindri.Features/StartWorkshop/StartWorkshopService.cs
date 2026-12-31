using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Workshop.Core;

namespace Aw.Sindri.Features.StartWorkshop;

/// <summary>Starts a checkout's app for the owner in person: only steps that a person approved (<see cref="IWorkshopStarts"/>).</summary>
/// <param name="callers">The caller.</param>
/// <param name="worktrees">Finds the checkout.</param>
/// <param name="starts">Reads the file, checks the approval and starts.</param>
internal sealed class StartWorkshopService(
    ICallerContextAccessor callers,
    IWorkshopWorktrees worktrees,
    IWorkshopStarts starts) : IService<StartWorkshopRequest, WorkshopRun>
{
    public async ValueTask<Result<WorkshopRun>> Handle(StartWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "starting a repo's app") is { } refused)
        {
            return refused;
        }

        var found = await worktrees.Find(request.Repo, request.Worktree, cancellationToken).ConfigureAwait(false);
        return found.IsError ? found.Error : await starts.Start(found.Value, cancellationToken).ConfigureAwait(false);
    }
}
