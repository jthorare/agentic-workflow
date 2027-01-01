using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;

namespace Aw.Sindri.Features.GetWorkshopRun;

/// <summary>Reads one run; a person or an agent session may.</summary>
/// <param name="callers">The caller.</param>
/// <param name="runner">Has the runs.</param>
internal sealed class GetWorkshopRunService(ICallerContextAccessor callers, IWorkshopRunner runner) : IService<GetWorkshopRunRequest, WorkshopRun>
{
    public ValueTask<Result<WorkshopRun>> Handle(GetWorkshopRunRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (OwnerCaller.Refusal(callers, "reading a repo's app") is { } refused)
        {
            return ValueTask.FromResult<Result<WorkshopRun>>(refused);
        }

        return ValueTask.FromResult<Result<WorkshopRun>>(runner.List().FirstOrDefault(r => string.Equals(r.Id.Value, request.Run, StringComparison.Ordinal)) is { } run
            ? run
            : SindriErrors.WorkshopRunUnknown.With("Sindri knows no such run since it started (sindri workshop status)"));
    }
}
