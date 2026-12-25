using Aw.Kernel.Services;
using Aw.Sindri.Core.Missions;
using Aw.Sindri.Features.Missions;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The mission routes (missions spec, "API and CLI"): GET /sindri/missions and /{id}, POST /{id}/approve, /pause, /resume, /cancel and /retry, and PUT /{id}/merge.
/// Approve, resume and cancel are the owner's only. All are a contract for now and refuse with SND-MISSION-020. Import is W26's.
/// </summary>
internal static class MissionEndpoints
{
    internal static RouteGroupBuilder MapMissionReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/missions", static async (IService<ListMissionsRequest, ListMissionsResponse> service, CancellationToken ct)
            => (await service.Handle(new ListMissionsRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/missions/{id}", static async (string id, IService<GetMissionRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new GetMissionRequest(id), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapMissionWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/missions/{id}/approve", static async (string id, MissionVersionBody body, IService<ApproveMissionRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new ApproveMissionRequest(id, body.Version), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/missions/{id}/pause", static async (string id, MissionVersionBody body, IService<PauseMissionRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new PauseMissionRequest(id, body.Version), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/missions/{id}/resume", static async (string id, MissionVersionBody body, IService<ResumeMissionRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new ResumeMissionRequest(id, body.Version), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/missions/{id}/cancel", static async (string id, MissionVersionBody body, IService<CancelMissionRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new CancelMissionRequest(id, body.Version), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPost("/missions/{id}/retry", static async (string id, MissionRetryBody body, IService<RetryMissionStageRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new RetryMissionStageRequest(id, body.Version, body.Stage), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapPut("/missions/{id}/merge", static async (string id, MissionMergeBody body, IService<SetMissionMergeRequest, MissionResponse> service, CancellationToken ct)
            => (await service.Handle(new SetMissionMergeRequest(id, body.Version, body.Merge, body.Stage, body.Wave), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal sealed record MissionVersionBody(long Version);

    internal sealed record MissionRetryBody(long Version, string Stage);

    internal sealed record MissionMergeBody(long Version, CardMerge Merge, string? Stage = null, int? Wave = null);
}
