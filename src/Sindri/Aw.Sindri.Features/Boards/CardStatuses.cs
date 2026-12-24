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
    /// <returns>The board.</returns>
    public async ValueTask<ComposedBoard> Fill(ComposedBoard board, CancellationToken cancellationToken)
    {
        bool Finished(string column) => BoardDoneColumn.Finished(column, board.Board.Columns);

        // a finished card whose pull request is no longer open: only a stored record says whether it merged or was closed
        var gone = board.Cards.Where(c => c.Pr is null && Finished(c.Card.Column)).Select(static c => c.Card.PrimaryPr).OfType<string>().ToList();
        IReadOnlyDictionary<string, ClosedPull>? closed = null;
        if (gone.Count > 0)
        {
            var read = await pulls.Closed(gone, cancellationToken).ConfigureAwait(false);

            // why: this only chooses between Merged and Done; a store that can't be read must not take the board away
            closed = read.IsError ? null : read.Value;
        }

        var now = clock.GetUtcNow();
        var asking = BoardWorkingSessions.Asking(collector.Current, now);
        var cards = board.Cards.Select(c => c with { Status = CardStatusRules.Of(Facts(c, asking, now, Finished(c.Card.Column), Merged(c.Card, closed))) }).ToList();
        var prOnly = board.PrOnly.Select(p => p with { Status = CardStatusRules.Of(Facts(p, asking, now)) }).ToList();
        return board with { Cards = cards, PrOnly = prOnly };
    }

    /// <summary>The status of a card no board shows any more (archived or removed): from the card alone.</summary>
    /// <param name="card">The card.</param>
    /// <param name="columns">Its board's columns; none when they are unknown.</param>
    /// <returns>Its status.</returns>
    public static CardStatus Of(BoardCardRow card, IReadOnlyList<string> columns) => CardStatusRules.Of(new CardFacts(
        card.HandsOff, Asking: false, AtWork: false, Run: null, BoardDoneColumn.Finished(card.Column, columns), IsShipped(card.Column), Merged: false));

    private CardFacts Facts(BoardCardView card, IReadOnlySet<string> asking, DateTimeOffset now, bool finished, bool merged)
    {
        var asks = BoardWorkingSessions.Count(card.Sessions, asking) > 0;
        var askingSince = asks ? Earliest(card.DecisionsSince, Began(SessionState.Asking, card.Sessions, now)) : card.DecisionsSince;
        return new(
            card.Card.HandsOff, card.Decisions is { Count: > 0 } || asks, card.WorkingSessions > 0, card.LatestRun,
            finished, IsShipped(card.Card.Column), merged, askingSince, card.WorkingSessions > 0 ? Began(SessionState.Running, card.Sessions, now) : null);
    }

    private CardFacts Facts(BoardPrOnlyCard card, IReadOnlySet<string> asking, DateTimeOffset now) => new(
        HandsOff: false, BoardWorkingSessions.Count(card.Sessions, asking) > 0, card.WorkingSessions > 0, Run: null, Finished: false, Shipped: false, Merged: false,
        Began(SessionState.Asking, card.Sessions, now), Began(SessionState.Running, card.Sessions, now));

    private DateTimeOffset? Began(SessionState state, IReadOnlyList<string> sessions, DateTimeOffset now) =>
        BoardWorkingSessions.Began(state, collector.Current, now, sessions);

    private static DateTimeOffset? Earliest(DateTimeOffset? one, DateTimeOffset? other) => one is null || other < one ? other ?? one : one;

    private static bool IsShipped(string column) => string.Equals(column, ShippedColumn, StringComparison.OrdinalIgnoreCase);

    private static bool Merged(BoardCardRow card, IReadOnlyDictionary<string, ClosedPull>? closed) =>
        closed is not null && card.PrimaryPr is { } pr && BoardPr.TryParse(pr, out var repo, out var number) && closed.TryGetValue(BoardPr.Format(repo, number), out var pull) && pull.Merged;
}
