using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Kernel.Services;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The open-PR radar as a list (boards spec D14, Boards PR 8): the PRs <see cref="OpenPrBoardComposer"/> gives a radar bucket, from one board or from every board with each PR once, hands-off cards left
/// out, most idle first. It reads what the board read reads, so it stores nothing and a views rebuild loses nothing. SND-BOARD-404 when the board id names no board.
/// </summary>
/// <param name="views">The boards.</param>
/// <param name="composer">Composes a board with its open PRs.</param>
/// <param name="status">How fresh the views are.</param>
/// <param name="callers">The caller; a read needs one.</param>
[AwQuery]
internal sealed class GetBoardPrRadarService(IBoardViewReader views, OpenPrBoardComposer composer, IProjectorStatus status,
    ICallerContextAccessor callers) : IService<GetBoardPrRadarRequest, GetBoardPrRadarResponse>
{
    public async ValueTask<Result<GetBoardPrRadarResponse>> Handle(GetBoardPrRadarRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (callers.Current is null)
        {
            return SindriErrors.AuthRefused.With("the radar needs a caller");
        }

        var boards = await Boards(request.Board, cancellationToken).ConfigureAwait(false);
        if (boards.IsError)
        {
            return boards.Error;
        }

        var found = new Dictionary<string, BoardPrRadarEntry>(StringComparer.Ordinal);
        foreach (var board in boards.Value)
        {
            var composed = await composer.Compose(board, cancellationToken).ConfigureAwait(false);
            if (composed.IsError)
            {
                return composed.Error;
            }

            if (composed.Value is { } value)
            {
                Collect(board, value, found);
            }
        }

        return new GetBoardPrRadarResponse(status.Current.AsOf, [.. found.Values.OrderBy(static e => e.UpdatedAt).ThenBy(static e => e.Pr, StringComparer.Ordinal)]);
    }

    // the board asked for, or every board oldest first
    private async ValueTask<Result<List<BoardRow>>> Boards(string? asked, CancellationToken cancellationToken)
    {
        var rows = await views.List<BoardRow>(ViewNames.Boards, cancellationToken).ConfigureAwait(false);
        if (rows.IsError)
        {
            return rows.Error;
        }

        var boards = rows.Value.Where(static b => !b.Archived).OrderBy(static b => b.CreatedAt).ThenBy(static b => b.Id.Value, StringComparer.Ordinal).ToList();
        if (asked is null)
        {
            return boards;
        }

        if (!BoardId.TryFrom(asked, out var id))
        {
            return SindriErrors.InvalidInput.With($"'{asked}' is not a board id");
        }

        boards = [.. boards.Where(b => b.Id == id)];
        return boards.Count == 0 ? SindriErrors.BoardNotFound.With($"No board {asked} (sindri board list shows them)") : boards;
    }

    private static void Collect(BoardRow board, ComposedBoard composed, Dictionary<string, BoardPrRadarEntry> found)
    {
        foreach (var pr in composed.Cards.Where(static c => !c.Card.HandsOff).Select(static c => c.Pr).OfType<BoardPrStatus>().Where(static p => p.Radar is not null))
        {
            _ = found.TryAdd(pr.Pr, Entry(board, pr));
        }

        foreach (var pr in composed.PrOnly.Select(static c => c.Pr).Where(static p => p.Radar is not null))
        {
            _ = found.TryAdd(pr.Pr, Entry(board, pr));
        }
    }

    // why: Collect passes only a PR whose radar bucket is set, so Value exists
    private static BoardPrRadarEntry Entry(BoardRow board, BoardPrStatus pr) =>
        new(board.Name, pr.Pr, pr.Title, pr.Author, pr.Url, pr.Radar.GetValueOrDefault(), pr.Ci, pr.Conflict, pr.UpdatedAt);
}
