using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// Reads a board and its session links for the list's board filter (issue 5537). The rule that decides each session is
/// <see cref="BoardSessionScope"/>, the same one the Rex Wall sync uses, so the Work -&gt; Wall and the Rex Wall show the same sessions.
/// </summary>
internal sealed class ListSessionsBoardScope(IViewReader views, IApprovedProfile? approvals = null, IRepoOrigins? origins = null, ICardLaunchNames? started = null)
{
    /// <summary>The board, the sessions linked to its open cards and the agents those cards started; null when no board was asked for.</summary>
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

        List<BoardCardRow> open = [.. cards.Value.Where(static c => !c.Archived)];
        var launched = started is null ? Results.Success<IReadOnlySet<string>>(new HashSet<string>(StringComparer.Ordinal)) : await started.Of(open, cancellationToken).ConfigureAwait(false);
        if (launched.IsError)
        {
            return launched.Error;
        }

        var repos = await BoardRepoClones.Repos(approvals, cancellationToken).ConfigureAwait(false);
        var linked = BoardSessionScope.LinkedSessions(board.Value, open, links.Value).Union(launched.Value, StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        return new BoardScope(board.Value, linked, BoardRepoClones.Of(board.Value.Repo, repos, origins));
    }

    /// <summary>A board and its linked sessions.</summary>
    /// <param name="Board">The board.</param>
    /// <param name="Linked">The ids of the sessions linked to an open card of it, and the names of the launches those cards link.</param>
    /// <param name="Clones">The profile repos cloned from the board's repo.</param>
    internal sealed record BoardScope(BoardRow Board, IReadOnlySet<string> Linked, IReadOnlySet<string>? Clones);
}
