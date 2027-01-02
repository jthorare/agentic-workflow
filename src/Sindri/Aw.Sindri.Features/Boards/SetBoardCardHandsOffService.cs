using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Turns hands-off on or off (boards spec REQ-9; desk, the owner's), with the card's lock held from the flag to the last cancel (<see cref="ICardAutomationGate.Owner"/>), so it
/// waits for a start or an automated move in flight on that card and none begins while it works. The order: the flag is recorded first (<see cref="IBoardCards.SetHandsOff"/>,
/// from then on every start is refused), then, for on, the card's runs in flight are cancelled (<see cref="BoardCardRunStop"/>). A cancel that fails leaves the card hands-off
/// and its run in the answer. Hands-off on for a card that has it records nothing and cancels again.
/// </summary>
/// <param name="gate">The card's lock.</param>
/// <param name="cards">The card writer.</param>
/// <param name="runs">Cancels the card's runs.</param>
/// <param name="callers">The caller.</param>
[AwUngatedCommand]
internal sealed class SetBoardCardHandsOffService(ICardAutomationGate gate, IBoardCards cards, BoardCardRunStop runs, ICallerContextAccessor callers) : IService<SetBoardCardHandsOffRequest, BoardCardHandsOffResponse>
{
    /// <summary>Who the cancelled runs' events name.</summary>
    internal const string By = "owner";

    public async ValueTask<Result<BoardCardHandsOffResponse>> Handle(SetBoardCardHandsOffRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var caller = BoardCardCalls.Caller(callers, "SetBoardCardHandsOff");
        if (caller.IsError)
        {
            return caller.Error;
        }

        var card = BoardCardCalls.Card(request.Card);
        return card.IsError
            ? card.Error
            : await gate.Owner(card.Value, ct => Write(caller.Value, card.Value, request, ct), cancellationToken).ConfigureAwait(false);
    }

    // with the lock held: the flag, then the cancels
    private async ValueTask<Result<BoardCardHandsOffResponse>> Write(CallerContext caller, BoardCardId card, SetBoardCardHandsOffRequest request, CancellationToken cancellationToken)
    {
        var written = await cards.SetHandsOff(new BoardCardFlagging(card, request.On, request.Version), cancellationToken).ConfigureAwait(false);
        if (written.IsError)
        {
            return written.Error;
        }

        var by = caller.Class == CallerClass.Session ? caller.Actor : By;
        var stopped = request.On ? await runs.Stop(card, by, cancellationToken).ConfigureAwait(false) : new BoardCardRunsStopped([], []);
        return new BoardCardHandsOffResponse(new CommandAccepted(caller.CommandId, written.Value.Sequence ?? 0), written.Value.Card, written.Value.Changed, stopped.Cancelled, stopped.StillRunning, stopped.Unread);
    }
}
