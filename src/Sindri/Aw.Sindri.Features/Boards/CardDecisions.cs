using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.HomeReads;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Puts on each card of a board the open decisions Home holds for it (issue 5251). Nothing is stored on the card: the Home view is the one place that says whether a decision is open.</summary>
internal static class CardDecisions
{
    /// <summary>The board with its cards' open decisions.</summary>
    /// <param name="board">The composed board.</param>
    /// <param name="views">The Home rows.</param>
    /// <param name="caller">The caller: a session gets its own repo's decisions only, as on Home.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board, or the read's error.</returns>
    internal static async ValueTask<Result<ComposedBoard>> Join(ComposedBoard board,
        IBoardViewReader views, CallerContext caller, CancellationToken cancellationToken)
    {
        if (board.Cards.Count == 0)
        {
            return board;
        }

        // why: view_home_rows indexes state, so querying open and snoozed skips 30-day retained done and muted rows
        var openRows = await views.Where<HomeRow>(ViewNames.HomeRows, ViewColumn.State, "open", cancellationToken).ConfigureAwait(false);
        if (openRows.IsError)
        {
            return openRows.Error;
        }

        var snoozedRows = await views.Where<HomeRow>(ViewNames.HomeRows, ViewColumn.State, "snoozed", cancellationToken).ConfigureAwait(false);
        if (snoozedRows.IsError)
        {
            return snoozedRows.Error;
        }

        var open = openRows.Value.Concat(snoozedRows.Value)
            .Where(r => r is { State: HomeState.Open or HomeState.Snoozed, Decision: { AnsweredOn: null, Card: not null } }
                && HomeSessionCut.Sees(caller, r) && HomeSessionCut.For(caller, r).Decision is not null)
            .ToLookup(static r => r.Decision?.Card?.Value, StringComparer.Ordinal);
        return board with
        {
            Cards = [.. board.Cards.Select(c => With(c, [.. open["card:" + c.Card.Id.Value].OrderBy(static r => r.State != HomeState.Open).ThenBy(static r => r.Id.Value, StringComparer.Ordinal)]))],
        };
    }

    private static BoardCardView With(BoardCardView card, List<HomeRow> rows) =>
        rows.Count == 0 ? card : card with { Decisions = [.. rows.Select(static r => r.Id)], DecisionsSince = rows.Min(static r => r.Since) };
}
