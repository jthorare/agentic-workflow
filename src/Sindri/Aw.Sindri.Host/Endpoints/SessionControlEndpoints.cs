using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.FocusSession;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/sessions/{provider}/{id}/focus (collector spec CA-4, #3023): owner-only terminal focus.</summary>
internal static class SessionControlEndpoints
{
    internal sealed record Body(DateTimeOffset? ExpectStartedAt = null);

    internal static RouteGroupBuilder MapSessionControls(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/sessions/{provider}/{id}/focus", static (string provider, string id, Body? body, IService<FocusSessionRequest, SessionFocusOutcome> svc, CancellationToken ct) => Send(provider, id, r => svc.Handle(new FocusSessionRequest(r, body?.ExpectStartedAt), ct)));
        return group;
    }

    private static async Task<IResult> Send<T>(string provider, string id, Func<SessionRef, ValueTask<Result<T>>> run) =>
        SessionRoute.Ref(provider, id) is var session && session.IsError ? session.ToHttpResult() : (await run(session.Value).ConfigureAwait(false)).ToHttpResult();
}
