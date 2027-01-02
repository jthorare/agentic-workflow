using Aw.Kernel.Services;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Linear;
using Aw.Sindri.Features.GetLinearSince;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>GET /sindri/linear/since[?after=] (Linear hub spec 2026-11-04 §3; query): what changed on the owner's issues since a marker. A person, also on a paired device, or an agent session, which gets Linear's text inside the untrusted fence and is refused while context reads from sessions are off (SND-CONTEXT-020); a call with no caller is SND-AUTH-002 (403); a marker this route never gave is SND-API-013 (400).</summary>
internal static class GetLinearSinceEndpoint
{
    internal static RouteGroupBuilder MapGetLinearSince(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/linear/since", static async Task<IResult> (string? after, IService<GetLinearSinceRequest, LinearSinceResponse> service, ICallerContextAccessor callers, ILinearIssueFencing fencing, CancellationToken ct) =>
        {
            var read = await service.Handle(new GetLinearSinceRequest(after), ct).ConfigureAwait(false);
            return read.IsError || callers.Current?.Class != CallerClass.Session ? read.ToHttpResult() : fencing.Since(read.Value);
        })
            .WithContract<Contracts.Linear.LinearSince>();
        return group;
    }
}
