using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.Boards;

/// <inheritdoc cref="IAskingCards"/>
internal sealed class BoardAskingCards(IViewReader views, OpenPrBoardComposer composer, ISessionSnapshot sessions) : IAskingCards
{
    public async ValueTask<Result<IReadOnlyList<AskingCard>>> Due(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var due = new List<AskingCard>();
        var scan = BoardWorkingSessions.Fresh(sessions.Current, now);
        // why: composing a board is the dear part, so it waits for a session that has asked long enough
        if (scan?.Sessions.Any(s => s.State == SessionState.Asking && IsDue(s.Since, now)) != true)
        {
            return due;
        }

        var boards = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        foreach (var board in boards.Value.Where(static b => !b.Archived))
        {
            var composed = await composer.Compose(board, cancellationToken).ConfigureAwait(false);
            if (composed.IsError)
            {
                return composed.Error;
            }

            due.AddRange(Asking(board, composed.Value?.Cards ?? [], scan, now));
        }

        return due;
    }

    private static IEnumerable<AskingCard> Asking(BoardRow board, IEnumerable<BoardCardView> cards, SessionSnapshot scan, DateTimeOffset now)
    {
        foreach (var card in cards)
        {
            if (BoardWorkingSessions.Began(SessionState.Asking, scan, now, card.Sessions) is { } since && IsDue(since, now))
            {
                yield return new AskingCard(new WaitingCard(card.Card.Id, card.Card.Title, board.Id, board.Name), since);
            }
        }
    }

    private static bool IsDue(DateTimeOffset since, DateTimeOffset now) => since != default && now - since >= WaitingRule.Delay;
}
