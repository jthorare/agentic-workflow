using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.StopWorkshop;

/// <summary>Ends a run for the owner in person.</summary>
/// <param name="callers">The caller.</param>
/// <param name="runner">Ends it.</param>
internal sealed class StopWorkshopService(ICallerContextAccessor callers, IWorkshopRunner runner) : IService<StopWorkshopRequest, WorkshopRun>
{
    public async ValueTask<Result<WorkshopRun>> Handle(StopWorkshopRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "stopping a repo's app") is { } refused)
        {
            return refused;
        }

        return WorkshopRunId.TryFrom(request.Run, out var id)
            ? await runner.Stop(id, cancellationToken).ConfigureAwait(false)
            : SindriErrors.WorkshopRunUnknown.With("Sindri knows no such run since it started (sindri workshop status)");
    }
}
