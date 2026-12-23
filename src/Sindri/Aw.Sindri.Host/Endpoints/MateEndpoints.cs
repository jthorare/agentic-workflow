using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Features.Mate;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// The Centralized Mate's routes (Boards PR 8): GET /sindri/mate says whether its session runs (the session name, the forwarder's port, the tmux socket and the attach command), and POST /sindri/mate/restart starts it or replaces the one that runs.
/// The Mate's own MCP route (/sindri/mate/mcp) is not here: only the forwarder, with the launch secret, reaches it.
/// </summary>
internal static class MateEndpoints
{
    private const double MaxWaitSeconds = 30 * 24 * 60 * 60;

    internal static RouteGroupBuilder MapMateRead(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/mate", static async (IService<GetMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new GetMateRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        _ = group.MapGet("/mate/events", static async (IService<WatchMateRequest, MateBatch> service, IHostApplicationLifetime lifetime, HttpContext context,
                long? after, [Microsoft.AspNetCore.Mvc.FromQuery(Name = "for")] double? seconds) =>
            (await Events(service, lifetime, context, new WaitAsked(after, seconds)).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    // one long wait (issue 5730): the client's disconnect and the control plane's stop both end it, and ending it acknowledges nothing.
    // It answers a Result for the route lambda to convert: a named method of this folder must not depend on the root namespace (ARCH-CYCLE-001).
    private static async Task<Result<MateBatch>> Events(IService<WatchMateRequest, MateBatch> service, IHostApplicationLifetime lifetime, HttpContext context, WaitAsked asked)
    {
        if (asked.Seconds is <= 0 or > MaxWaitSeconds)
        {
            return SindriErrors.InvalidInput.With("'for' is a number of seconds above 0");
        }

        context.Response.Headers.CacheControl = "no-store";
        using var either = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, lifetime.ApplicationStopping);
        try
        {
            var request = new WatchMateRequest(asked.After, asked.Seconds is { } wait ? TimeSpan.FromSeconds(wait) : null);
            return await service.Handle(request, either.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lifetime.ApplicationStopping.IsCancellationRequested)
        {
            return SindriErrors.NotRunning.With("Sindri is stopping; watch again when it is back");
        }
    }

    internal static RouteGroupBuilder MapMateWrites(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/mate/restart", static async (IService<RestartMateRequest, MateStatus> service, CancellationToken ct) =>
            (await service.Handle(new RestartMateRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }

    private sealed record WaitAsked(long? After, double? Seconds);
}
