using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

public static partial class GraphFence
{
    /// <summary>Wraps the board write port: board creation and card upserts, links and moves are recorded as "would have" rows during test runs.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IBoardWritePort BoardWrites(IBoardWritePort live) => new FencedBoardWrites(live);

    /// <summary>Wraps the board wake port: a test run tells no agent and starts none.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IBoardWakePort BoardWake(IBoardWakePort live) => new FencedBoardWake(live);

    /// <summary>Wraps the draft pull request port: a test run pushes nothing and opens no pull request.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IDraftPullPort DraftPull(IDraftPullPort live) => new FencedDraftPull(live);

    private sealed class FencedBoardWrites(IBoardWritePort live) : IBoardWritePort
    {
        public ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.CreateBoard(board, cancellationToken);
            }

            GraphTestRecorder.Record(board.Repo is null ? $"would have: create board '{board.Name}'" : $"would have: create board '{board.Name}' for '{board.Repo}'");
            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(board.Name + "\n" + board.Repo));
            return Done(new BoardMade(BoardId.From("brd_" + Convert.ToHexStringLower(hash)[..16]), board.Name, board.Repo));
        }

        public ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.UpsertCard(card, cancellationToken);
            }

            var notes = card.Notes is null ? string.Empty : " and replace its notes";
            GraphTestRecorder.Record($"would have: upsert board card '{card.Title}' on '{card.Board.Value}'{notes}");
            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(card.Board.Value + "\n" + card.Title + "\n" + card.LinearIssue + "\n" + card.LocalKey));
            return Done(new BoardCardMade(BoardCardId.From("crd_" + Convert.ToHexStringLower(hash)[..16]),
                card.Board, card.Column ?? CardContracts.DefaultBoard.Columns[0], Version: 1, Changed: true));
        }

        public ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.LinkCard(link, cancellationToken);
            }

            GraphTestRecorder.Record($"would have: link {link.Kind.ToString().ToLowerInvariant()} '{link.Reference}' onto '{link.Card.Value}'");
            return Done(new BoardCardLinkedResult(link.Card, Version: 1, link.Primary && link.Kind == Events.BoardCardLinkKind.Pr ? link.Reference : null, Changed: true));
        }

        public ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken)
        {
            if (!GraphTestRecorder.Active)
            {
                return live.MoveCard(move, cancellationToken);
            }

            GraphTestRecorder.Record($"would have: move '{move.Card.Value}' to '{move.Column}'");
            return Done(new BoardCardMovedResult(move.Card, move.Column, Version: 1, Changed: true));
        }
    }
}
