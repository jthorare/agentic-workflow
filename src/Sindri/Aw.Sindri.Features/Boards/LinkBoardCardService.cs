using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;
using Microsoft.Extensions.Logging;

namespace Aw.Sindri.Features.Boards;

/// <summary>Links a card (issue 5247; desk, the owner's) through <see cref="IBoardCards.Link"/>, serialized under <see cref="ICardAutomationGate"/>.</summary>
/// <param name="cards">The card writer.</param>
/// <param name="gate">The per-card lock, serializing version-bumping writes.</param>
/// <param name="views">Says whether Sindri launched the session a link names.</param>
/// <param name="callers">The caller.</param>
/// <param name="logger">Notes a refused proof or review mark.</param>
[AwUngatedCommand]
internal sealed class LinkBoardCardService(
    IBoardCards cards, ICardAutomationGate gate, IBoardViewReader views, ICallerContextAccessor callers, ILogger<LinkBoardCardService> logger)
    : IService<LinkBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(LinkBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "LinkBoardCard");
        if (caller.IsError)
        {
            return caller.Error;
        }

        if (WorkflowMarks.Refusal(caller.Value, request.Reference, logger) is { } refused)
        {
            return refused;
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var linked = BoardCardCalls.Answer(
            caller.Value,
            await gate.Owner(card.Value, ct => cards.Link(new BoardCardLinking(card.Value, request.Kind, request.Reference ?? string.Empty, request.Primary, request.From, request.Version), ct), cancellationToken).ConfigureAwait(false));
        return linked.IsSuccess && request.Kind == BoardCardLinkKind.Session
            ? linked.Value with { Warning = await Unknown(request.Reference ?? string.Empty, cancellationToken).ConfigureAwait(false) }
            : linked;
    }

    // The link is kept either way: a session can live where Sindri cannot see it. A read that fails says nothing.
    private async ValueTask<string?> Unknown(string reference, CancellationToken cancellationToken)
    {
        var launches = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        var ids = new HashSet<string>(StringComparer.Ordinal) { CardSessionLinks.Id(reference) };
        return launches.IsError || launches.Value.Any(l => CardSessionLinks.Names(l, ids))
            ? null
            : "No session that Sindri launched has this id. The link is kept, but 'board card reply' cannot reach it.";
    }
}
