using Aw.Kernel;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.Graph.Blocks;

public static partial class GraphFence
{
    /// <summary>Wraps the board write port: board creation and card upsert are recorded as "would have" rows during test runs.</summary>
    /// <param name="live">The live port.</param>
    /// <returns>The fenced port.</returns>
    public static IBoardWritePort BoardWrites(IBoardWritePort live) => new FencedBoardWrites(live);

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

            GraphTestRecorder.Record($"would have: upsert board card '{card.Title}' on '{card.Board.Value}'");
            var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(card.Board.Value + "\n" + card.Title + "\n" + card.LinearIssue + "\n" + card.LocalKey));
            return Done(new BoardCardMade(BoardCardId.From("crd_" + Convert.ToHexStringLower(hash)[..16]), card.Board, card.Column ?? Boards.DefaultBoard.Columns[0], Version: 1, Changed: true));
        }
    }
}
