using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>Creates a board for a workflow under <see cref="ICommandGate"/> and <see cref="ViewsReady.Wait"/> so duplicate-name checks never read stale views.</summary>
/// <param name="createBoard">Creates the board.</param>
/// <param name="callers">Enters 'service:workflow'.</param>
/// <param name="commandGate">Serializes board creation against concurrent writers.</param>
/// <param name="ledger">Reads ledger head for view catch-up.</param>
/// <param name="progress">Waits for views to reach ledger head.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class WorkflowBoardCreator(CreateBoardService createBoard, ICallerContextAccessor callers,
    ICommandGate commandGate, IBoardLedger ledger, IProjectorStatus progress)
{
    public async ValueTask<Result<BoardMade>> Create(BoardToCreate board, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(board);
        using var hold = await commandGate.Enter(cancellationToken).ConfigureAwait(false);
        if (hold is null)
        {
            return WorkflowWriteErrors.Busy;
        }

        var ready = await ViewsReady.Wait(progress, ledger, "the board wasn't created", cancellationToken).ConfigureAwait(false);
        if (ready.IsError)
        {
            return ready.Error;
        }

        using var entered = callers.EnterService("workflow");
        var created = await createBoard.Handle(new CreateBoardRequest(board.Name, board.Repo, board.ProjectKey, Columns: board.Columns), cancellationToken).ConfigureAwait(false);
        return created.IsError ? created.Error : new BoardMade(created.Value.Board.Id, created.Value.Board.Name, created.Value.Board.Repo, created.Value.Board.ProjectKey);
    }
}
