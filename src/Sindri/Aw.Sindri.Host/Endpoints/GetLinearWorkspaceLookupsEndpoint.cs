using Aw.Kernel.Services;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.GetLinearWorkspaceLookups;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/linear/lookups (issue 5257; query): what the Linear filters offer for every picked team at once, with the projects and initiatives, and which parts the last sync couldn't read. Owner only: a session is
/// SND-CONTEXT-020 (403). One team's lists are GET /sindri/linear/lookups/{team}.
/// </summary>
internal static class GetLinearWorkspaceLookupsEndpoint
{
    internal static RouteGroupBuilder MapGetLinearWorkspaceLookups(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/lookups", static async (IService<GetLinearWorkspaceLookupsRequest, LinearWorkspaceLookupsResponse> service, CancellationToken ct)
            => (await service.Handle(new GetLinearWorkspaceLookupsRequest(), ct).ConfigureAwait(false)).ToHttpResult());
        return group;
    }
}
