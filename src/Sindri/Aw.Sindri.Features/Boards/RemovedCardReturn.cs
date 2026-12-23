using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The add box asked for the issue of a card that was removed from its board (issue 5952): the card comes back the way 'board card restore' brings it back, then goes to the
/// column the issue was typed in. The move starts nothing, as a restore and an add start nothing.
/// </summary>
/// <param name="restore">Restores the card.</param>
/// <param name="cards">Moves it.</param>
/// <param name="gate">The card's lock.</param>
internal sealed class RemovedCardReturn(ArchiveBoardCardService restore, IBoardCards cards, ICardAutomationGate gate)
{
    /// <summary>Brings the card back.</summary>
    /// <param name="caller">Who asked.</param>
    /// <param name="card">The removed card.</param>
    /// <param name="column">The column it was typed in, or null to leave it where it was.</param>
    /// <param name="cancellationToken">Cancels the writes.</param>
    /// <returns>The card as it now is, or the error of a write.</returns>
    internal async ValueTask<Result<BoardCardResponse>> Bring(CallerContext caller, BoardCardId card, string? column, CancellationToken cancellationToken)
    {
        var restored = await restore.Handle(new ArchiveBoardCardRequest(card.Value, Archived: false, Version: null), cancellationToken).ConfigureAwait(false);
        return restored.IsError || column is null
            ? restored
            : BoardCardCalls.Answer(caller, await gate.Owner(card, ct => cards.Move(new BoardCardMoving(card, column, Version: null), ct), cancellationToken).ConfigureAwait(false));
    }
}
