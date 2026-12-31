using Aw.Kernel.Services;
using Aw.Kernel;
using Aw.Sindri.Core.Commands;
using Aw.Workshop.Core;

namespace Aw.Sindri.Features.ListWorkshopRuns;

/// <summary>Reads the runs; a person or an agent session may.</summary>
/// <param name="callers">The caller.</param>
/// <param name="runner">Has them.</param>
internal sealed class ListWorkshopRunsService(ICallerContextAccessor callers, IWorkshopRunner runner) : IService<ListWorkshopRunsRequest, ListWorkshopRunsResponse>
{
    public ValueTask<Result<ListWorkshopRunsResponse>> Handle(ListWorkshopRunsRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<ListWorkshopRunsResponse>>(OwnerCaller.Refusal(callers, "reading a repo's app") is { } refused ? refused : new ListWorkshopRunsResponse(runner.List()));
}
