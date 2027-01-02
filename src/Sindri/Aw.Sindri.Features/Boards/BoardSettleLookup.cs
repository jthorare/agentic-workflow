using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>View reads for <see cref="BoardSettler"/> and <see cref="BoardCardWaker"/>: resolves a card by PR once views are current, and reads the board's last column.</summary>
/// <param name="views">The boards and cards views.</param>
/// <param name="ledger">The ledger head used to wait for current views before PR lookup.</param>
/// <param name="progress">The projector status for view freshness.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardSettleLookup(IBoardViewReader views, IBoardLedger ledger, IProjectorStatus progress)
{
    /// <summary>Finds the stored card whose primary PR matches <paramref name="formattedPr"/> (case-insensitive) once views reach the ledger head.</summary>
    internal async ValueTask<Result<BoardCardRow?>> FindByPr(string formattedPr, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "the pull request's card was not looked up", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var indexed = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.PrimaryPr, formattedPr, cancellationToken).ConfigureAwait(false);
        if (indexed.IsError)
        {
            return indexed.Error;
        }

        if (indexed.Value.Count > 0)
        {
            return PickCard(indexed.Value);
        }

        var all = await views.List<BoardCardRow>(ViewNames.BoardCards, cancellationToken).ConfigureAwait(false);
        if (all.IsError)
        {
            return all.Error;
        }

        var matched = all.Value
            .Where(c => c.PrimaryPr is not null && BoardPr.TryParse(c.PrimaryPr, out var repo, out var num) && string.Equals(BoardPr.Format(repo, num), formattedPr, StringComparison.Ordinal))
            .ToList();
        return matched.Count == 0 ? Results.Success<BoardCardRow?>(value: null) : PickCard(matched);
    }

    // why: the last column is where finished work ends up, as BoardCardRules.ReopenColumn reads it; boards can name it anything
    internal async ValueTask<Result<string>> LastColumn(BoardCardRow card, CancellationToken cancellationToken)
    {
        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        return board.Value is { Columns: [.., var last] }
            ? last
            : SindriErrors.GraphBlockFailed.With($"board_settle: the board {card.Board.Value} has no columns");
    }

    internal async ValueTask<Result<bool>> AutoMoveIsOff(BoardCardRow card, CancellationToken cancellationToken)
    {
        var ready = await ViewsReady.Wait(progress, ledger, "Auto-move was not read", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, card.Board.Value, cancellationToken).ConfigureAwait(false);
        return board.IsError ? board.Error : board.Value is { AutoMove: false };
    }

    private static BoardCardRow PickCard(IReadOnlyList<BoardCardRow> cards) =>
        cards.OrderBy(static c => c.Archived).ThenBy(static c => c.Id.Value, StringComparer.Ordinal).First();
}
