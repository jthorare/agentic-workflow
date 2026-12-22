using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Core.Boards;

/// <summary>Reads only a human's page of confirmed replies. Session calls never touch the view.</summary>
internal sealed class BoardReplyHistory(IViewReader views)
{
    internal sealed record Page(IReadOnlyList<BoardCardReplyRow> Rows, long? Next);

    internal async ValueTask<Result<Page>> Read(BoardCardId card, bool human, CancellationToken cancellationToken, long? before = null, int limit = 25)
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
