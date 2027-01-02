using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Core.CardContracts;

/// <summary>What <see cref="IBoardCards.Move"/> writes.</summary>
/// <param name="Card">The card.</param>
/// <param name="Column">The column to move it to, one of its board's.</param>
/// <param name="Version">The card version the caller saw; null writes on whatever the card is now.</param>
/// <param name="Automated">True for a move automation makes (a workflow step): a hands-off card refuses it with SND-BOARD-003. False for the owner's move.</param>
public sealed record BoardCardMoving(BoardCardId Card, string Column, long? Version = null, bool Automated = false)
{
    /// <summary>True to archive the card as part of the move (post-merge settle); false keeps or restores it on the active board.</summary>
    public bool Archive { get; init; }

    /// <summary>The run whose success makes the move (Auto-move, issue 5567); null for every other move.</summary>
    public WorkflowRunId? Run { get; init; }
}
