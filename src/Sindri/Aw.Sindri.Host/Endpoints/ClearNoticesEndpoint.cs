using Aw.Kernel.Services;
using Aw.Sindri.Features.MarkWorkflowRunSeen;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/needs-you/notices/clear: the owner clears the notes shown to them.</summary>
internal static class ClearNoticesEndpoint
{
    internal static RouteGroupBuilder MapClearNotices(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/needs-you/notices/clear", static async (ClearNoticesRequest body, IService<ClearNoticesRequest, ClearNoticesResponse> service, CancellationToken ct) =>
            (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Notices.ClearNoticesBody, Contracts.Notices.NoticesCleared>();
        return group;
    }
}
