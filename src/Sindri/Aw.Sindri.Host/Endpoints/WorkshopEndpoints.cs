using Aw.Kernel.Services;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Features.ApproveWorkshop;
using Aw.Sindri.Features.DraftWorkshop;
using Aw.Sindri.Features.GetWorkshop;
using Aw.Sindri.Features.WriteWorkshopDraft;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/workshop?repo=&amp;worktree= reads how a checkout's app starts; POST /sindri/workshop/approve is a person's yes to it.</summary>
internal static class WorkshopEndpoints
{
    internal static RouteGroupBuilder MapWorkshopReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/workshop", static async (string? repo, string? worktree, IService<GetWorkshopRequest, GetWorkshopResponse> service, CancellationToken ct)
            => (await service.Handle(new GetWorkshopRequest(repo, worktree), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workshop.WorkshopView>();
        _ = group.MapGet("/workshop/draft", static async (string? repo, string? worktree, IService<DraftWorkshopRequest, DraftWorkshopResponse> service, CancellationToken ct)
            => (await service.Handle(new DraftWorkshopRequest(repo, worktree), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Home.Http.DraftWorkshopResponse>();
        return group;
    }

    internal static RouteGroupBuilder MapWorkshopWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/workshop/approve", static async (ApproveWorkshopRequest body, IService<ApproveWorkshopRequest, WorkshopApproval> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Workshop.ApproveWorkshopBody, Contracts.Workshop.WorkshopApprovalView>();
        _ = group.MapPost("/workshop/draft/write", static async (WriteWorkshopDraftRequest body, IService<WriteWorkshopDraftRequest, WriteWorkshopDraftResponse> service, CancellationToken ct)
            => (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Home.Http.WriteWorkshopDraftRequest, Contracts.Home.Http.WriteWorkshopDraftResponse>();
        return group;
    }
}
