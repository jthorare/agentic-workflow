using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Features.ListSessions;

namespace Aw.Sindri.Host.Endpoints;

internal static class ListSessionsEndpoint
{
    internal static RouteGroupBuilder MapListSessions(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/sessions", static async (string? provider, string? state, string? repo, string? inWorkflow, string? board, string? fence, IService<ListSessionsRequest, SessionList> service, ICallerContextAccessor callers, ISessionFencing fencing, CancellationToken ct) =>
        {
            var filter = SessionRoute.Provider(provider).Bind(p => SessionRoute.State(state)
                .Bind(s => ItemRoute.Repo(repo).Bind(r => SessionRoute.InWorkflow(inWorkflow).Bind(w => SessionRoute.Board(board).Map(b => new ListSessionsRequest(p, s, r, w) { Board = b })))));
            if (filter.IsError)
            {
                return filter.ToHttpResult();
            }

            var list = await service.Handle(filter.Value, ct).ConfigureAwait(false);
            return !list.IsError && BoardEndpoints.Fenced(callers, fence) ? fencing.List(list.Value) : list.ToHttpResult();
        })
            .WithContract<Contracts.Sessions.SessionList>();
        return group;
    }
}
