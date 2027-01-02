using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.Boards;

/// <inheritdoc cref="IAskingCards"/>
/// <remarks>It composes no board: composing reads pull requests, which needs a caller, and the look that calls this has none.</remarks>
[AwService(AwServiceLifetime.Scoped, typeof(IAskingCards))]
internal sealed class BoardAskingCards(IBoardViewReader views, ISessionSnapshot sessions) : IAskingCards
{
    public async ValueTask<Result<IReadOnlyList<AskingCard>>> Due(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var all = await Read(now, WaitingRule.Delay, cancellationToken).ConfigureAwait(false);
        return all.IsError ? all.Error : all.Value.DistinctBy(static a => (a.Card.Card, a.Since)).ToList();
    }

    public ValueTask<Result<IReadOnlyList<AskingCard>>> All(DateTimeOffset now, CancellationToken cancellationToken) =>
        Read(now, TimeSpan.Zero, cancellationToken);

    // the cards with a session that has asked for at least 'atLeast', each with every one of its asking sessions
    private async ValueTask<Result<IReadOnlyList<AskingCard>>> Read(DateTimeOffset now, TimeSpan atLeast, CancellationToken cancellationToken)
    {
        if (Asking(sessions.Current, now, atLeast) is not { } only)
        {
            return Array.Empty<AskingCard>();
        }

        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        var local = await LocalWork.Read(views, cancellationToken).ConfigureAwait(false);
        if (local.IsError)
        {
            return local.Error;
        }

        var live = boards.Value.Where(static b => !b.Archived).ToDictionary(static b => b.Id);
        var cards = local.Value.Cards.Where(c => !c.Archived && !c.Removed && live.TryGetValue(c.Board, out var board) && board.Shows(c.Id)).ToList();
        var launched = await CardLaunches.Read(views, cards, (only, null), now, cancellationToken).ConfigureAwait(false);
        return launched.IsError ? launched.Error : Told(cards, live, local.Value, (only, launched.Value), now - atLeast);
    }

    // the fresh scan cut down to its asking sessions; null when none has asked for long enough
    private static SessionSnapshot? Asking(SessionSnapshot? current, DateTimeOffset now, TimeSpan atLeast)
    {
        if (BoardWorkingSessions.Fresh(current, now) is not { } scan)
        {
            return null;
        }

        var asking = scan.Sessions.Where(static s => s.State == SessionState.Asking && s.Since != default).ToList();
        return asking.Exists(s => s.Since <= now - atLeast) ? scan with { Sessions = asking } : null;
    }

    // why: every asking session of a card that has one due, so a second one is marked with the first and is not told on its own later
    private static List<AskingCard> Told(List<BoardCardRow> cards, Dictionary<BoardId, BoardRow> boards, LocalWork local, (SessionSnapshot Asking, CardLaunches Launched) at, DateTimeOffset askedBy)
    {
        var told = new List<AskingCard>();
        // why: a session that a link or a launch holds is that card's, whatever issue its title names
        var held = local.Links.Select(static l => BoardLiveSessionMetadata.BareId(l.Session.Value)).Concat(at.Launched.Claimed).ToHashSet(StringComparer.Ordinal);
        foreach (var card in cards)
        {
            var on = On(card, local, at, held).ToList();
            if (on.Exists(s => s.Since <= askedBy))
            {
                var waiting = new WaitingCard(card.Id, card.Title, card.Board, boards[card.Board].Name);
                told.AddRange(on.Select(s => new AskingCard(waiting, s.Since) { Reason = s.Reason, Tool = s.Tool, Launch = s.LaunchId, Repo = s.Repo }));
            }
        }

        return told;
    }

    // the card's linked and launched sessions, and those named after its issue that nothing holds
    private static IEnumerable<ObservedSession> On(BoardCardRow card, LocalWork local, (SessionSnapshot Asking, CardLaunches Launched) at, HashSet<string> held)
    {
        var mine = at.Launched.Add(card.Id, local.SessionsOf(card.Id, card.PrimaryPr, card.IssueKey)).Select(BoardLiveSessionMetadata.BareId).ToHashSet(StringComparer.Ordinal);
        var own = at.Asking.Sessions.Where(s => mine.Overlaps(BoardWorkingSessions.Names(s)));
        return own.Union(BoardWorkingSessions.On(card, local, at.Asking).Where(s => !held.Overlaps(BoardWorkingSessions.Names(s))));
    }
}
