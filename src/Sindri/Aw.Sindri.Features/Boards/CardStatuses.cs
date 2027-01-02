using Aw.Kernel.Registration;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards.WipQueue;

namespace Aw.Sindri.Features.Boards;

/// <summary>Gives each card of a composed board its status (seam A), after its run and its agents are joined to it. It reads nothing: the board already says which closed pull requests merged.</summary>
/// <param name="collector">The session collector's latest pass: which agents ask.</param>
/// <param name="clock">How old that pass is.</param>
/// <param name="queue">The cards that wait for a free agent slot, when wired.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class CardStatuses(ISessionSnapshot collector, TimeProvider clock, AgentWipQueue? queue = null)
{
    private const string ShippedColumn = "Shipped";

    /// <summary>Fills <see cref="BoardCardView.Status"/> and <see cref="BoardPrOnlyCard.Status"/>.</summary>
    /// <param name="board">The board.</param>
    /// <param name="files">The launch marker files, which say that an agent left work running; null when not wired.</param>
    /// <returns>The board.</returns>
    public ComposedBoard Fill(ComposedBoard board, ILaunchSignals? files = null)
    {
        bool Finished(string column) => BoardDoneColumn.Finished(column, board.Board.Columns);

        var now = clock.GetUtcNow();
        var asking = BoardWorkingSessions.Asking(collector.Current, now);
        DateTimeOffset? Left(IReadOnlyList<string> sessions) => BoardOwnWork.Since(sessions, collector.Current, files, now);

        CardFacts Joined(BoardCardView c) =>
            Facts(c, asking, now, Finished(c.Card.Column)) with { BackgroundSince = Left(c.Sessions), StartFailedAt = c.StartFailedAt };

        var cards = board.Cards.Select(c => c with { Status = CardStatusRules.Of(Queued(c.Card, Joined(c))) }).ToList();
        var prOnly = board.PrOnly.Select(p => p with { Status = CardStatusRules.Of(Facts(p, asking, now) with { BackgroundSince = Left(p.Sessions) }) }).ToList();
        return board with { Cards = cards, PrOnly = prOnly };
    }

    /// <summary>The status of a card no board shows any more (archived or removed): from the card alone.</summary>
    /// <param name="card">The card.</param>
    /// <param name="columns">Its board's columns; none when they are unknown.</param>
    /// <returns>Its status.</returns>
    public static CardStatus Of(BoardCardRow card, IReadOnlyList<string> columns) => CardStatusRules.Of(new CardFacts(
        card.HandsOff, Asking: false, AtWork: false, Run: null, BoardDoneColumn.Finished(card.Column, columns), IsShipped(card.Column), Merged: false));

    private CardFacts Queued(BoardCardRow card, CardFacts facts) =>
        queue?.Place(card.Id, card.Column) is { } place ? facts with { QueuedLine = place.Line, QueuedSince = place.Since } : facts;

    private CardFacts Facts(BoardCardView card, IReadOnlySet<string> asking, DateTimeOffset now, bool finished)
    {
        var asks = BoardWorkingSessions.Count(card.Sessions, asking) > 0;
        var askingSince = asks ? Earliest(card.DecisionsSince, Began(SessionState.Asking, card.Sessions, now)) : card.DecisionsSince;
        return new(
            card.Card.HandsOff, card.Decisions is { Count: > 0 } || asks, card.WorkingSessions > 0, card.LatestRun,
            finished, IsShipped(card.Card.Column), card.PrMerged == true, askingSince, card.WorkingSessions > 0 ? Began(SessionState.Running, card.Sessions, now) : null);
    }

    private CardFacts Facts(BoardPrOnlyCard card, IReadOnlySet<string> asking, DateTimeOffset now) => new(
        HandsOff: false, BoardWorkingSessions.Count(card.Sessions, asking) > 0, card.WorkingSessions > 0, Run: null, Finished: false, Shipped: false, Merged: false,
        Began(SessionState.Asking, card.Sessions, now), Began(SessionState.Running, card.Sessions, now));

    private DateTimeOffset? Began(SessionState state, IReadOnlyList<string> sessions, DateTimeOffset now) =>
        BoardWorkingSessions.Began(state, collector.Current, now, sessions);

    private static DateTimeOffset? Earliest(DateTimeOffset? one, DateTimeOffset? other) => one is null || other < one ? other ?? one : one;

    private static bool IsShipped(string column) => string.Equals(column, ShippedColumn, StringComparison.OrdinalIgnoreCase);
}
