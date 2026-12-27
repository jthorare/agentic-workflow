using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.TerminalSocket;
using Aw.Sindri.Host.Statuses;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>
/// GET /sindri/sessions/{provider}/{id}/terminal (agents spec §15.8): the terminal WebSocket. It looks up the session's tmux pane first, so a bad ref (400), a session
/// without a pane (SND-AGENT-015, 409) or a gone one (SND-AGENT-016, 404) answers as plain HTTP before the upgrade. Then it upgrades and hands the socket to
/// <see cref="TerminalSocketSession"/>. The human token travels in the first message, never in the URL. A browser Origin is refused before the upgrade (SND-API-008),
/// and a plain request answers 400. It is a GET whose one service call is the pane lookup query; the route carries the command marker for the Origin refusal only.
/// </summary>
internal static class TerminalSocketEndpoint
{
    internal static RouteGroupBuilder MapTerminalSocket(this RouteGroupBuilder group)
    {
        _ = group.MapGet("/sessions/{provider}/{id}/terminal", Terminal).WithMetadata(CommandRouteMetadata.Instance);
        return group;
    }

    // A method group like the event stream's: after its one service call (the pane lookup, AW1004) the socket is a long-lived stream, not a reply.
    private static async Task<IResult> Terminal(HttpContext context, string provider, string id, IService<FindTerminalPaneRequest, FindTerminalPaneResponse> find, IHumanTokenStore tokens)
    {
        var session = SessionRoute.Ref(provider, id);
        if (session.IsError)
        {
            return Refused(session.Error);
        }

        var pane = await find.Handle(new FindTerminalPaneRequest(session.Value), context.RequestAborted).ConfigureAwait(false);
        // why: "can't tell yet" is upgraded and closed with 4017. As an HTTP refusal it would be a 503, which a paired device reads as "remote access is off" (#6261)
        if (pane.IsError && !string.Equals(pane.Error.Code, SindriErrors.AgentPaneUnknown.Code, StringComparison.Ordinal))
        {
            return Refused(pane.Error);
        }

        if (!context.WebSockets.IsWebSocketRequest)
        {
            return Refused(SindriErrors.InvalidInput.With("This route is a WebSocket: connect with ws://"));
        }

        // The pane source, limiter and clock come from the container like the event stream's opener does, to stay inside AW1006's five parameters.
        // The 12-stream limiter slot is acquired inside TerminalSocketSession AFTER hello token authentication so unauthenticated connections cannot exhaust the cap.
        var limiter = context.RequestServices.GetRequiredService<TerminalSocketLimiter>();
        var source = context.RequestServices.GetRequiredService<ITerminalPaneSource>();
        var time = context.RequestServices.GetRequiredService<TimeProvider>();
        var held = (await tokens.Read(context.RequestAborted).ConfigureAwait(false)).Match(static token => token, static _ => null);
        using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);
        var stopping = context.RequestServices.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping;
        using var cut = CancellationTokenSource.CreateLinkedTokenSource(Remote.RemoteGate.Withdrawn(context), stopping);
        using var channel = new WebSocketTerminalChannel(socket, cut.Token);
        using var ends = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted, cut.Token);
        // why: a paired device has no human token; the remote gate already proved its credential on this connection, and a revoke aborts it (boards PR 13)
        var paired = Remote.RemoteGate.Caller(context) is { RemoteDevice: not null };
        var terminal = new TerminalSocketSession(source, token => paired || held?.Matches(token) == true, time, limiter, context.RequestServices.GetService<TerminalInputTimes>());
        await terminal.Run(session.Value, channel, ends.Token).ConfigureAwait(false);
        return TypedResults.Empty;
    }

    private static Microsoft.AspNetCore.Http.HttpResults.ProblemHttpResult Refused(Error error) => TypedResults.Problem(title: error.Code, detail: error.Message, statusCode: ErrorStatus.Of(error.Kind));
}
