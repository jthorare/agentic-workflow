using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards.FixProofs;

/// <summary>The card a call names.</summary>
internal static class ProofCards
{
    /// <summary>Finds the card.</summary>
    /// <param name="cards">The cards.</param>
    /// <param name="typed">The id as sent.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>Its id, SND-API-INVALID for a word that is no id, or SND-CARD-404.</returns>
    internal static async ValueTask<Result<BoardCardId>> Find(IBoardCards cards, string? typed, CancellationToken cancellationToken)
    {
        var card = BoardCardCalls.Card(typed);
        if (card.IsError)
        {
            return card.Error;
        }

        var read = await cards.Get(card.Value, cancellationToken).ConfigureAwait(false);
        return read.IsError ? read.Error
            : read.Value is null ? SindriErrors.CardNotFound.With($"No card {card.Value.Value} (sindri board show <board> --json lists a board's cards)")
            : card.Value;
    }
}
