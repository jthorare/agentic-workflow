using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>Reads only a human's page of confirmed replies. Session calls never touch the view.</summary>
public sealed class BoardReplyHistory(IViewReader views)
{
    /// <summary>One page, newest first.</summary>
    /// <param name="Rows">The replies.</param>
    /// <param name="Next">The cursor of the next page, or null.</param>
    public sealed record Page(IReadOnlyList<BoardCardReplyRow> Rows, long? Next);

    /// <summary>Reads one page.</summary>
    /// <param name="card">The card.</param>
    /// <param name="human">False reads nothing.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <param name="before">Exclusive cursor.</param>
    /// <param name="limit">1 to 100.</param>
    /// <returns>The page.</returns>
    public async ValueTask<Result<Page>> Read(BoardCardId card, bool human, CancellationToken cancellationToken, long? before = null, int limit = 25)
    {
        if (!human)
        {
            return new Page([], Next: null);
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

        return rows.Value.Count > limit ? new Page([.. rows.Value.Take(limit)], rows.Value[limit - 1].Sequence) : new Page(rows.Value, Next: null);
    }
}
