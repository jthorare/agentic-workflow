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
    internal static async ValueTask<Result<ComposedBoard>> Join(ComposedBoard board, IViewReader views, CallerContext caller, CancellationToken cancellationToken)
    {
        var rows = await views.List<HomeRow>(ViewNames.HomeRows, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var open = rows.Value
            .Where(r => r is { State: HomeState.Open or HomeState.Snoozed, Decision: { AnsweredOn: null, Card: not null } } && HomeSessionCut.Sees(caller, r))
            .ToLookup(static r => r.Decision?.Card?.Value, static r => r.Id, StringComparer.Ordinal);
        return board with
        {
            Cards = [.. board.Cards.Select(c => open["card:" + c.Card.Id.Value].OrderBy(static id => id.Value, StringComparer.Ordinal).ToList() is { Count: > 0 } ids ? c with { Decisions = ids } : c)],
        };
    }
}
