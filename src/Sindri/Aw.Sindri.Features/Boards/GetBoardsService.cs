using Aw.Kernel;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The boards (boards spec D14): without an id the list from the 'boards' view, oldest first; with one the board composed at read time by <see cref="OpenPrBoardComposer"/> (its stored cards with the live state of their PRs, and the open PRs
/// no card holds as PR-only cards). SND-BOARD-404 when no board has that id; SND-API-INVALID when the id isn't an id. Both reads first make the default board of each profile
/// repo no board reads yet (<see cref="DefaultBoards"/>, issue 5044), and show it before the views hold it.
/// </summary>
/// <param name="views">The boards.</param>
/// <param name="composer">Composes one board with the open PRs.</param>
/// <param name="defaults">Makes the default boards that are missing.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
/// <param name="launchFiles">The launch marker files for live skill waiting state, when wired.</param>
/// <param name="runProgress">Loads live workflow step progress and launch heartbeats, when wired.</param>
internal sealed class GetBoardsService(
    IViewReader views,
    OpenPrBoardComposer composer,
    DefaultBoards defaults,
    IProjectorStatus status,
    ICallerContextAccessor callers,
    ILaunchFiles? launchFiles = null,
    CardRunProgressReader? runProgress = null) : IService<GetBoardsRequest, GetBoardsResponse>
{
    // what the closed fold needs; "Show all" asks for more, up to the cap
    private const int FinishedShown = 2;
    private const int FinishedMost = 200;

    public async ValueTask<Result<GetBoardsResponse>> Handle(GetBoardsRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is not { } caller)
        {
            return SindriErrors.AuthRefused.With("the boards need a caller");
        }

        var rows = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var links = await views.List<SessionLinkRow>(ViewNames.SessionLinks, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        var sessions = links.Value.OrderByDescending(static l => l.At).ThenBy(static l => l.Session.Value, StringComparer.Ordinal).ToList();
        var made = await defaults.Ensure(rows.Value, cancellationToken).ConfigureAwait(false);
        var boards = rows.Value.Where(static b => !b.Archived).Concat(made).OrderBy(static b => b.CreatedAt).ThenBy(static b => b.Id.Value, StringComparer.Ordinal).ToList();
        return request.Board is null
            ? new GetBoardsResponse(status.Current.AsOf, boards, Board: null, sessions)
            : await One(request, made, new GetBoardsResponse(status.Current.AsOf, boards, Board: null, sessions), caller, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<Result<GetBoardsResponse>> One(GetBoardsRequest request, IReadOnlyList<BoardRow> made, GetBoardsResponse list, CallerContext caller, CancellationToken cancellationToken)
    {
        var board = request.Board;
        if (!BoardId.TryFrom(board, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{board}' is not a board id");
        }

        // a default board made by this read, or one the views don't hold yet, is composed from its recorded row
        var composed = made.FirstOrDefault(b => b.Id == id) is { } fresh
            ? await composer.Compose(fresh, cancellationToken).ConfigureAwait(false)
            : await composer.Compose(id, cancellationToken).ConfigureAwait(false);
        if (composed.IsError)
        {
            return composed.Error;
        }

        if (composed.Value is null)
        {
            return SindriErrors.BoardNotFound.With($"No board {board} (sindri board list shows them)");
        }

        var joined = await CardDecisions.Join(composed.Value, views, caller, cancellationToken).ConfigureAwait(false);
        if (joined.IsError)
        {
            return joined.Error;
        }

        var withRuns = await CardRuns.Join(joined.Value, views, launchFiles, cancellationToken, runProgress).ConfigureAwait(false);
        return withRuns.IsError ? withRuns.Error : list with { Board = FirstFinished(withRuns.Value, Math.Clamp(request.Finished ?? FinishedShown, 0, FinishedMost)) };
    }

    // why: no notes; the fold doesn't draw them, a restore doesn't need them, and every board read would carry them
    private static ComposedBoard FirstFinished(ComposedBoard board, int take) =>
        board.Finished is { } finished ? board with { Finished = [.. finished.Take(take).Select(static card => card with { Notes = null })] } : board;
}
