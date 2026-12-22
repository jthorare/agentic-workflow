using Aw.Kernel.Services;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Centralized Mate's routes (Boards PR 8): GET /sindri/mate says whether its session runs (the session name, the forwarder's port, the tmux socket and the attach command), and POST /sindri/mate/restart starts it or replaces the one that runs.
/// The Mate's own MCP route (/sindri/mate/mcp) is not here: only the forwarder, with the launch secret, reaches it.
/// </summary>
internal static class MateEndpoints
{
    internal static RouteGroupBuilder MapMateRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/mate", static async (IService<GetMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new GetMateRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    internal static RouteGroupBuilder MapMateWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/mate/restart", static async (IService<RestartMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new RestartMateRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
