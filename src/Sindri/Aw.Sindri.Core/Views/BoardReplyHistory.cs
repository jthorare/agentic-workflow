using Aw.Kernel;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Views;

/// <summary>Reads only a human's page of confirmed replies. Session calls never touch the view.</summary>
public sealed class BoardReplyHistory(IBoardViewReader views)
{
    /// <summary>Reads one page.</summary>
    /// <param name="card">The card.</param>
    /// <param name="human">False reads nothing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="before">Exclusive cursor.</param>
    /// <param name="limit">1 to 100.</param>
    /// <returns>The page.</returns>
    public async ValueTask<Result<BoardReplyPage>> Read(BoardCardId card, bool human, CancellationToken cancellationToken, long? before = null, int limit = 25)
    {
        if (!human)
        {
            return new BoardReplyPage([], Next: null);
        }

        if (before is <= 0 || limit is < 1 or > 100)
        {
            return SindriErrors.InvalidInput.With("Use a positive reply cursor and a limit from 1 through 100.");
        }

        var upper = before is { } seq ? BoardCardHistoryRow.Key(card, seq) : card.Value + "0";
        var rows = await views.RangeDescending<BoardCardReplyRow>(ViewNames.BoardCardReplies, card.Value + "/", upper, limit + 1, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        return rows.Value.Count > limit ? new BoardReplyPage([.. rows.Value.Take(limit)], rows.Value[limit - 1].Sequence) : new BoardReplyPage(rows.Value, Next: null);
    }
}
