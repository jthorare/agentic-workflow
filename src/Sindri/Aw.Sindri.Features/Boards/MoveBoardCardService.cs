using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Moves a card by hand (boards spec REQ-9; desk, the owner's) through <see cref="IBoardCards.Move"/>, with the card's lock held (<see cref="ICardAutomationGate.Owner"/>): it
/// waits for an automated move or start in flight on that card, so the owner's move lands after it and is the one that stays.
/// When column-to-workflow bindings exist on the board (issue 5248), dispatches matching 'exit' and 'enter' bindings after a column change.
/// </summary>
/// <param name="gate">The card's lock.</param>
/// <param name="cards">The card writer.</param>
/// <param name="callers">The caller.</param>
/// <param name="dispatcher">Optional column-to-workflow binding dispatcher (issue 5248).</param>
internal sealed class MoveBoardCardService(ICardAutomationGate gate, IBoardCards cards, ICallerContextAccessor callers, IBoardBindingDispatcher? dispatcher = null) : IService<MoveBoardCardRequest, BoardCardResponse>
{
    public async ValueTask<Result<BoardCardResponse>> Handle(MoveBoardCardRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var owner = BoardCardCalls.Owner(callers, "MoveBoardCard");
        if (owner.IsError)
        {
            return owner.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        if (card.IsError)
        {
            return card.Error;
        }

        var priorColumn = await PriorColumn(card.Value, cancellationToken).ConfigureAwait(false);
        var move = new BoardCardMoving(card.Value, request.Column ?? string.Empty, request.Version);
        var written = await gate.Owner(card.Value, ct => cards.Move(move, ct), cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess && written.Value.Changed)
        {
            await DispatchMove(priorColumn, written.Value.Card, cancellationToken).ConfigureAwait(false);
        }

        return BoardCardCalls.Answer(owner.Value, written);
    }

    private async ValueTask<string?> PriorColumn(BoardCardId card, CancellationToken cancellationToken)
    {
        if (dispatcher is null)
        {
            return null;
        }

        var before = await cards.Get(card, cancellationToken).ConfigureAwait(false);
        return before.IsSuccess ? before.Value?.Card.Column : null;
    }

    private async ValueTask DispatchMove(string? priorColumn, BoardCardRow moved, CancellationToken cancellationToken)
    {
        if (dispatcher is null || string.Equals(priorColumn, moved.Column, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _ = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventExit, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
        _ = await dispatcher.DispatchTransition(new BoardBindingTransition(moved.Id, moved.Version, BoardBindingRules.EventEnter, priorColumn, moved.Column), cancellationToken).ConfigureAwait(false);
    }
}
