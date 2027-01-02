using Aw.Sindri.Contracts.Routes;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.SessionExit;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/sessions/{launchId}/exit (API spec §8.1; issue): 'session wrap' says the agent exited with a code; proven by the launch's own proof.</summary>
internal static class SessionExitEndpoint
{
    internal static RouteGroupBuilder MapSessionExit(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{launchId}/exit", static async (string launchId, Contracts.Sessions.Http.SessionExitBody body, HttpRequest http,
                IService<SessionExitRequest, SessionExitResponse> service, CancellationToken ct) =>
        {
            if (body.SessionId is { } id && !Core.Ids.SessionId.TryFrom(id.Value, out _))
            {
                return HttpResults.Problem(Core.SindriErrors.InvalidInput.With("invalid session id"));
            }

            Core.Ids.SessionId? session = body.SessionId is { } value ? Core.Ids.SessionId.From(value.Value) : null;
            var launch = LaunchRoute.Launch(launchId);
            return launch.IsError
                ? launch.ToHttpResult()
                : (await service.Handle(new SessionExitRequest(launch.Value, new LaunchSecret(http.Headers[SindriHeaders.LaunchSecret].ToString()),
                    body.ExitCode, session, SessionLimits.ToDomain(body.Limit)), ct).ConfigureAwait(false)).ToHttpResult();
        })
            .WithContract<Contracts.Sessions.Http.SessionExitBody, Contracts.Sessions.Http.SessionExitResponse>();
        return group;
    }
}
