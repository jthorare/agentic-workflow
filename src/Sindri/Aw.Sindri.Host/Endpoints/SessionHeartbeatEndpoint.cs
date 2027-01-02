using Aw.Sindri.Contracts.Routes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.SessionHeartbeat;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/sessions/{launchId}/heartbeat (API spec §8.1; issue): 'session wrap' says the session is alive; proven by the launch's own proof, never by the caller class.</summary>
internal static class SessionHeartbeatEndpoint
{
    internal static RouteGroupBuilder MapSessionHeartbeat(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{launchId}/heartbeat", static async (string launchId, Contracts.Sessions.Http.SessionHeartbeatBody body, HttpRequest http,
                IService<SessionHeartbeatRequest, SessionHeartbeatResponse> service, CancellationToken ct) =>
        {
            if (body.SessionId is { } id && !Core.Ids.SessionId.TryFrom(id.Value, out _))
            {
                return HttpResults.Problem(Core.SindriErrors.InvalidInput.With("invalid session id"));
            }

            Core.Ids.SessionId? session = body.SessionId is { } value ? Core.Ids.SessionId.From(value.Value) : null;
            var launch = LaunchRoute.Launch(launchId);
            return launch.IsError
                ? launch.ToHttpResult()
                : (await service.Handle(new SessionHeartbeatRequest(launch.Value, new LaunchSecret(http.Headers[SindriHeaders.LaunchSecret].ToString()),
                    session), ct).ConfigureAwait(false)).ToHttpResult();
        }).WithMetadata(OwnProofRoute.Instance)
            .WithContract<Contracts.Sessions.Http.SessionHeartbeatBody, Contracts.Sessions.Http.SessionHeartbeatResponse>();
        return group;
    }
}
