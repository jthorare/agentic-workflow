using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// Decides who works on a red pull request (issue 5979), under the lock of its card (<see cref="ICardAutomationGate"/>), so hands-off lands before all of it or after it. A pull request without a card,
/// a hands-off card and a card off its board wake nobody. Then the runs are read (<see cref="BoardWakeRuns"/>), then the card's running agent is told (<see cref="BoardWakeMessenger"/>).
/// Only a card with no open run and no running agent gets a new one.
/// </summary>
/// <param name="gate">The card's lock and the hands-off check.</param>
/// <param name="lookup">Finds the card of a pull request.</param>
/// <param name="runs">What the run rows say.</param>
/// <param name="messenger">Tells the card's agent.</param>
internal sealed class BoardCardWaker(ICardAutomationGate gate, BoardSettleLookup lookup, BoardWakeRuns runs, BoardWakeMessenger messenger) : IBoardWakePort
{
    public async ValueTask<Result<BoardWoken>> Wake(BoardWakeAsk ask, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        var found = await lookup.FindByPr(ask.Pr, cancellationToken).ConfigureAwait(false);
        if (found.IsError)
        {
            return found.Error;
        }

        if (found.Value is not { Archived: false } card)
        {
            return new BoardWoken(BoardWakeBranch.Skip, Card: null, "no card on a board holds this pull request");
        }

        var woken = await gate.Automated(card.Id, (row, ct) => Held(ask, row, ct), cancellationToken).ConfigureAwait(false);
        return woken.IsError && string.Equals(woken.Error.Code, SindriErrors.CardHandsOff.Code, StringComparison.Ordinal)
            ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card is hands-off")
            : woken;
    }

    private async ValueTask<Result<BoardWoken>> Held(BoardWakeAsk ask, BoardCardRow card, CancellationToken cancellationToken)
    {
        var read = await runs.Read(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return read.Error;
        }

        if (read.Value.Skip is { } busy)
        {
            return new BoardWoken(BoardWakeBranch.Skip, card.Id, busy);
        }

        var told = await messenger.Tell(ask, card.Id, cancellationToken).ConfigureAwait(false);
        if (told.IsError)
        {
            return told.Error;
        }

        return told.Value ?? (read.Value.CardRun
            ? new BoardWoken(BoardWakeBranch.Skip, card.Id, "the card's run is between two agents and goes on by itself")
            : new BoardWoken(BoardWakeBranch.Start, card.Id, "no agent of the card is running"));
    }
}
