using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshopBootstrap;

/// <summary>Returns the loopback proxy cookie bootstrap handoff for an active workshop run. Owner-only: agent sessions, the Home Mate, and paired devices are refused.</summary>
internal sealed class GetWorkshopBootstrapService(
    ICallerContextAccessor callers,
    IWorkshopRunner runner,
    IWorkshopFrontDoor frontDoors) : IService<GetWorkshopBootstrapRequest, GetWorkshopBootstrapResponse>
{
    public ValueTask<Result<GetWorkshopBootstrapResponse>> Handle(GetWorkshopBootstrapRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.RefusalUnlessOwner(callers, "authenticating a Workshop browser session") is { } refused)
        {
            return ValueTask.FromResult<Result<GetWorkshopBootstrapResponse>>(refused);
        }

        var run = runner.List().FirstOrDefault(r => string.Equals(r.Id.Value, request.Run, StringComparison.Ordinal));
        if (run is null)
        {
            return ValueTask.FromResult<Result<GetWorkshopBootstrapResponse>>(
                SindriErrors.WorkshopRunUnknown.With("Sindri knows no such run since it started (sindri workshop status)"));
        }

        var handoff = frontDoors.ReadFrontDoor(run.Id);
        return ValueTask.FromResult<Result<GetWorkshopBootstrapResponse>>(
            new GetWorkshopBootstrapResponse(run.Id, handoff?.FrontDoorUrl, handoff?.BootstrapUrl));
    }
}
