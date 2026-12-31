using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.GetWorkshopBootstrap;
using Aw.Sindri.Features.GetWorkshopRun;
using Aw.Sindri.Features.GetWorkshopXray;
using Aw.Sindri.Features.ListWorkshopRuns;
using Aw.Sindri.Features.StartWorkshop;
using Aw.Sindri.Features.StopWorkshop;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// POST /sindri/workshop/start starts a checkout's app, GET /sindri/workshop/runs and /sindri/workshop/runs/{run} read each step, its port and its last lines, and POST /sindri/workshop/runs/{run}/stop ends
/// it. An agent session or the Home Mate gets the lines inside the untrusted fence.
/// </summary>
internal static class WorkshopRunEndpoints
{
    internal static RouteGroupBuilder MapWorkshopRunReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workshop/runs", static async (IService<ListWorkshopRunsRequest, ListWorkshopRunsResponse> service, ICallerContextAccessor callers, IWorkshopFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new ListWorkshopRunsRequest(), ct).ConfigureAwait(false), callers, fencing))
            .WithContract<Contracts.Workshop.WorkshopRunList>();
        _ = group.MapGet("/workshop/runs/{run}", static async (string run, IService<GetWorkshopRunRequest, WorkshopRun> service, ICallerContextAccessor callers, IWorkshopFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new GetWorkshopRunRequest(run), ct).ConfigureAwait(false), callers, fencing))
            .WithContract<Contracts.Workshop.WorkshopRunView>();
        _ = group.MapGet("/workshop/runs/{run}/xray", static async (string run, IService<GetWorkshopXrayRequest, GetWorkshopXrayResponse> service, ICallerContextAccessor callers, IWorkshopFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new GetWorkshopXrayRequest(run), ct).ConfigureAwait(false), callers, fencing))
            .WithContract<Contracts.Workshop.WorkshopXrayView>();
        _ = group.MapGet("/workshop/runs/{run}/bootstrap", static async (string run, HttpResponse response, IService<GetWorkshopBootstrapRequest, GetWorkshopBootstrapResponse> service, CancellationToken ct) =>
        {
            response.Headers.CacheControl = "no-store";
            return (await service.Handle(new GetWorkshopBootstrapRequest(run), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Workshop.WorkshopBootstrapView>();
        return group;
    }

    internal static RouteGroupBuilder MapWorkshopRunWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/workshop/start", static async (StartWorkshopRequest body, IService<StartWorkshopRequest, WorkshopRun> service, ICallerContextAccessor callers, IWorkshopFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(body, ct).ConfigureAwait(false), callers, fencing))
            .WithContract<Contracts.Workshop.StartWorkshopBody, Contracts.Workshop.WorkshopRunView>();
        _ = group.MapPost("/workshop/runs/{run}/stop", static async (string run, IService<StopWorkshopRequest, WorkshopRun> service, ICallerContextAccessor callers, IWorkshopFencing fencing, CancellationToken ct)
            => Answer(await service.Handle(new StopWorkshopRequest(run), ct).ConfigureAwait(false), callers, fencing))
            .WithContract<Contracts.Workshop.WorkshopRunView>();
        return group;
    }

    internal static IResult Answer<T>(Result<T> answer, ICallerContextAccessor callers, IWorkshopFencing fencing) =>
        answer.IsSuccess && callers.Current is { Class: CallerClass.Session } or { IsMate: true } ? fencing.Fenced(answer.Value) : answer.ToHttpResult();
}
