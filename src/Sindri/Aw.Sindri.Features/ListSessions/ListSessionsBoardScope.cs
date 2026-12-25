using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.ListSessions;

/// <summary>
/// Reads a board and its session links for the list's board filter (issue 5537). The rule that decides each session is
/// <see cref="BoardSessionScope"/>, the same one the Rex Wall sync uses, so the Work -&gt; Wall and the Rex Wall show the same sessions.
/// </summary>
internal sealed class ListSessionsBoardScope(IViewReader views, IApprovedProfile? approvals = null, IRepoOrigins? origins = null)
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

        var clone = await Clone(board.Value.Repo, cancellationToken).ConfigureAwait(false);
        return new BoardScope(board.Value, BoardSessionScope.LinkedSessions(board.Value, cards.Value, links.Value), clone);
    }

    /// <summary>A board and its linked sessions.</summary>
    /// <param name="Board">The board.</param>
    /// <param name="Linked">The ids of the sessions linked to an open card of it.</param>
    /// <param name="ClonedAs">The profile repo cloned from the board's repo, when one matches.</param>
    // why: the board names its repo 'owner/name', a session names the profile repo, which takes its folder's name (issue 6468)
    private async ValueTask<string?> Clone(string? boardRepo, CancellationToken cancellationToken)
    {
        if (boardRepo is null || approvals is null || origins is null)
        {
            return null;
        }

        var approved = await approvals.Latest(cancellationToken).ConfigureAwait(false);
        return approved.IsSuccess && approved.Value is { } loaded
            ? GitHubPlaces.CloneOf(boardRepo, (loaded.Profile.Repos ?? []).ToDictionary(static r => r.Name, static r => r.Path, StringComparer.OrdinalIgnoreCase), origins)
            : null;
    }

    internal sealed record BoardScope(BoardRow Board, IReadOnlySet<string> Linked, string? ClonedAs);
}
