using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// Reads a board and its session links for the list's board filter (issue 5537). The rule that decides each session is
/// <see cref="BoardSessionScope"/>, the same one the Rex Wall sync uses, so the Work -&gt; Wall and the Rex Wall show the same sessions.
/// </summary>
internal sealed class ListSessionsBoardScope(IViewReader views)
{
    /// <summary>The board and the sessions linked to its open cards; null when no board was asked for.</summary>
    internal async ValueTask<Result<BoardScope?>> For(BoardId? boardId, CancellationToken cancellationToken)
    {
        if (boardId is not { } id)
        {
            return default(BoardScope?);
        }

        var board = await views.Get<BoardRow>(ViewNames.Boards, id.Value, cancellationToken).ConfigureAwait(false);
        if (board.IsError)
        {
            return board.Error;
        }

        if (board.Value is null)
        {
            return SindriErrors.BoardNotFound.With($"No board {id.Value} (sindri board list shows them)");
        }

        // why: the Wall asks on every session event, so read only this board's cards; the links are one row per session, so they stay a full read.
        var cards = await views.Where<BoardCardRow>(ViewNames.BoardCards, ViewColumn.Board, id.Value, cancellationToken).ConfigureAwait(false);
        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        if (cards.IsError || links.IsError)
        {
            return cards.IsError ? cards.Error : links.Error;
        }

        return new BoardScope(board.Value, BoardSessionScope.LinkedSessions(board.Value, cards.Value, links.Value));
    }

    /// <summary>A board and its linked sessions.</summary>
    /// <param name="Board">The board.</param>
    /// <param name="Linked">The ids of the sessions linked to an open card of it.</param>
    internal sealed record BoardScope(BoardRow Board, IReadOnlySet<string> Linked);
}
