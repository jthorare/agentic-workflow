using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.GetLinearLookups;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/linear/lookups/{team} (Linear hub spec 2026-11-04 §3; query): a team's states, members, labels and cycles. A team never synced answers 200 with empty lists. An agent session gets Linear's names inside the untrusted fence.</summary>
internal static class GetLinearLookupsEndpoint
{
    internal static RouteGroupBuilder MapGetLinearLookups(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/lookups/{team}", static async Task<IResult> (string team, IService<GetLinearLookupsRequest, LinearLookupsResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetLinearLookupsRequest(team), ct).ConfigureAwait(false);
            return read.IsError || callers.Current?.Class != CallerClass.Session ? read.ToHttpResult() : fencing.Lookups(read.Value);
        })
            .WithContract<Contracts.Linear.LinearLookups>();
        return group;
    }
}
