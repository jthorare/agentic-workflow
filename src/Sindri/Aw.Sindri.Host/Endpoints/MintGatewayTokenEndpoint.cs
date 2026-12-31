using Aw.Kernel.Services;
using Aw.Sindri.Features.MintGatewayToken;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/gateway/tokens (command; a person or an agent session): body {"pwd": "&lt;absolute directory&gt;"}. 200 is a one-hour bearer token for /sindri/gateway/mcp, scoped to the profiled repo that holds the directory, shown once. SND-GATEWAY-001 (503) while the profile leaves the gateway off; SND-GATEWAY-002 (404) outside every profiled repo; SND-AUTH-002 for a service or a call with no caller.</summary>
internal static class MintGatewayTokenEndpoint
{
    internal static RouteGroupBuilder MapMintGatewayToken(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/gateway/tokens", static async (MintGatewayTokenRequest body, IService<MintGatewayTokenRequest, MintGatewayTokenResponse> service, HttpContext http, CancellationToken ct) =>
        {
            http.Response.Headers.CacheControl = "no-store";   // the answer holds a bearer token
            return (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Home.Http.MintGatewayTokenRequest, Contracts.Home.Http.MintGatewayTokenResponse>();
        return group;
    }
}
