using Aw.Kernel.Services;
using Aw.Sindri.Features.FocusRexSession;

namespace Aw.Sindri.Host.Endpoints;

/// <summary>POST /sindri/rex/focus (boards spec D6; command, a person or an agent session): body {"block": "&lt;id&gt;"}. 200 is the block and its session; SND-BOARD-005 (503) when Rex can't focus it and the card shows its Peek terminal; SND-API-INVALID (400) for an id that isn't one.</summary>
internal static class FocusRexSessionEndpoint
{
    internal static RouteGroupBuilder MapFocusRexSession(this RouteGroupBuilder group)
    {
        _ = group.MapPost("/rex/focus", static async (FocusRexSessionRequest body, IService<FocusRexSessionRequest, FocusRexSessionResponse> service, CancellationToken ct) =>
            (await service.Handle(body, ct).ConfigureAwait(false)).ToHttpResult())
            .WithContract<Contracts.Boards.FocusRexBody, Contracts.Boards.FocusRexResult>();
        return group;
    }
}
