using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Sessions;

namespace Aw.Sindri.Features.Boards;

/// <summary>Gives each card of a composed board its status (seam A), after its run and its agents are joined to it.</summary>
/// <param name="pulls">Which pull requests merged.</param>
/// <param name="collector">The session collector's latest pass: which agents ask.</param>
/// <param name="clock">How old that pass is.</param>
internal sealed class CardStatuses(IOpenPrIndex pulls, ISessionSnapshot collector, TimeProvider clock)
{
    private const string ShippedColumn = "Shipped";

    /// <summary>Fills <see cref="BoardCardView.Status"/> and <see cref="BoardPrOnlyCard.Status"/>.</summary>
    /// <param name="board">The board.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The board, or the error of the read.</returns>
    public async ValueTask<Result<ComposedBoard>> Fill(ComposedBoard board, CancellationToken cancellationToken)
    {
        var last = board.Board.Columns.Count > 0 ? board.Board.Columns[^1] : null;
        bool Finished(string column) => BoardDoneColumn.Is(column) || string.Equals(column, last, StringComparison.OrdinalIgnoreCase);

        // a finished card whose pull request is no longer open: only a stored record says whether it merged or was closed
        var gone = board.Cards.Where(c => c.Pr is null && Finished(c.Card.Column)).Select(static c => c.Card.PrimaryPr).OfType<string>().ToList();
        IReadOnlyDictionary<string, ClosedPull>? closed = null;
        if (gone.Count > 0)
        {
            var read = await pulls.Closed(gone, cancellationToken).ConfigureAwait(false);
            if (read.IsError)
            {
                return read.Error;
            }

            closed = read.Value;
        }

        var asking = BoardWorkingSessions.Asking(collector.Current, clock.GetUtcNow());
        var cards = board.Cards.Select(c => c with { Status = CardStatusRules.Of(Facts(c, asking, Finished(c.Card.Column), Merged(c.Card, closed))) }).ToList();
        var prOnly = board.PrOnly.Select(p => p with
        {
            Status = CardStatusRules.Of(new CardFacts(HandsOff: false, BoardWorkingSessions.Count(p.Sessions, asking) > 0, p.WorkingSessions > 0, Run: null, Finished: false, Shipped: false, Merged: false, p.Pr.UpdatedAt)),
        }).ToList();
        return board with { Cards = cards, PrOnly = prOnly };
    }

    /// <summary>The status of a card no board shows any more (archived or removed): from the card alone.</summary>
    /// <param name="card">The card.</param>
    /// <returns>Its status.</returns>
    public static CardStatus Of(BoardCardRow card) => CardStatusRules.Of(new CardFacts(
        card.HandsOff, Asking: false, AtWork: false, Run: null, BoardDoneColumn.Is(card.Column), IsShipped(card.Column), Merged: false, card.UpdatedAt));

    private static CardFacts Facts(BoardCardView card, IReadOnlySet<string> asking, bool finished, bool merged) => new(
        card.Card.HandsOff, card.Decisions is { Count: > 0 } || BoardWorkingSessions.Count(card.Sessions, asking) > 0, card.WorkingSessions > 0, card.LatestRun,
        finished, IsShipped(card.Card.Column), merged, card.Card.UpdatedAt);

    private static bool IsShipped(string column) => string.Equals(column, ShippedColumn, StringComparison.OrdinalIgnoreCase);

    private static bool Merged(BoardCardRow card, IReadOnlyDictionary<string, ClosedPull>? closed) =>
        closed is not null && card.PrimaryPr is { } pr && BoardPr.TryParse(pr, out var repo, out var number) && closed.TryGetValue(BoardPr.Format(repo, number), out var pull) && pull.Merged;
}
