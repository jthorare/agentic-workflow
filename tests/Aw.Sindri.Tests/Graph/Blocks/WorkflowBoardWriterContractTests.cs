using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.Graph.Blocks;

/// <summary>Runs <see cref="BoardWritePortContract"/> against the real <see cref="WorkflowBoardWriter"/>.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkflowBoardWriterContractTests : BoardWritePortContract
{
    protected override async ValueTask<(IBoardWritePort Port, Func<BoardCardId, ValueTask> MarkHandsOff)> Create()
    {
        var h = await BoardCardsHarness.Start();
        var gate = new CardAutomationGate(h.Boards.Views.Views, h.Boards.Slice.Store, h.Boards.Views.Progress);
        var inner = BoardWriteBlocksTests.Writer(h, gate);
        var catchingUp = new CatchingUpPort(inner, h);
        return (catchingUp, Mark);

        async ValueTask Mark(BoardCardId card)
        {
            using (h.Boards.Human())
            {
                _ = (await h.Cards(gate).SetHandsOff(new BoardCardFlagging(card, HandsOff: true), TestContext.Current.CancellationToken)).Value;
            }

            await h.Boards.CatchUp();
        }
    }

    // why: BoardCardsHarness uses a manual projector, so contract calls catch up views between sequential calls as the live projector does
    private sealed class CatchingUpPort(IBoardWritePort inner, BoardCardsHarness harness) : IBoardWritePort
    {
        public async ValueTask<Result<BoardMade>> CreateBoard(BoardToCreate board, CancellationToken cancellationToken)
        {
            var result = await inner.CreateBoard(board, cancellationToken);
            await harness.Boards.CatchUp();
            return result;
        }

        public async ValueTask<Result<BoardCardMade>> UpsertCard(BoardCardToUpsert card, CancellationToken cancellationToken)
        {
            var result = await inner.UpsertCard(card, cancellationToken);
            await harness.Boards.CatchUp();
            return result;
        }

        public async ValueTask<Result<BoardCardMovedResult>> MoveCard(BoardCardToMove move, CancellationToken cancellationToken)
        {
            var result = await inner.MoveCard(move, cancellationToken);
            await harness.Boards.CatchUp();
            return result;
        }

        public async ValueTask<Result<BoardCardLinkedResult>> LinkCard(BoardCardToLink link, CancellationToken cancellationToken)
        {
            var result = await inner.LinkCard(link, cancellationToken);
            await harness.Boards.CatchUp();
            return result;
        }
    }
}
