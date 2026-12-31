using Aw.Kernel.Services;
using Aw.Sindri.Features.Banners;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET and POST /sindri/notifications: whether a banner says that something waits, and turning it on or off (issue 3026).</summary>
internal static class NotificationEndpoints
{
    internal static RouteGroupBuilder MapNotificationReads(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/notifications", static async (IService<GetBannersRequest, BannersResponse> service, CancellationToken ct) =>
            (await service.Handle(new GetBannersRequest(), ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.BannersView>();
        return group;
    }

    internal static RouteGroupBuilder MapNotificationWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/notifications", static async (SetBannersRequest request, IService<SetBannersRequest, BannersResponse> service, CancellationToken ct) =>
            (await service.Handle(request, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.BannersView, Contracts.BannersView>();
        return group;
    }
}
