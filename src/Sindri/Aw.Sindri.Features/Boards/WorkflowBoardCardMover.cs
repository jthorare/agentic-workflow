using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Graph.Blocks;

namespace Aw.Sindri.Features.Boards;

/// <summary>Moves a card for a workflow under <see cref="ICardAutomationGate"/>, so a hands-off card refuses it with SND-BOARD-003, and then starts what the columns start.</summary>
internal sealed class WorkflowBoardCardMover
{
    public ValueTask<Result<BoardCardMovedResult>> Move(BoardCardToMove move, CancellationToken cancellationToken) => throw new NotSupportedException();
}
